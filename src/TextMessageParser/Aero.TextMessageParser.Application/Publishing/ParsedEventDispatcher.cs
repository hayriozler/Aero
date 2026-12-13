using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Messaging;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Application.Publishing;

/// <summary>
/// Publishes the parsed events of every tenant that has a text parser database and the Scanner interface. Every tenant has a
/// run of its own, so a tenant whose database is down or whose queue is missing does not hold the others back. A tenant that
/// fails is tried again after a wait that doubles up to <see cref="EventPublishingOptions.MaxBackoff"/>; nothing is given up.
/// </summary>
public sealed class ParsedEventDispatcher(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, IParsedEventPublisher publisher,
    IOptions<EventPublishingOptions> options, ILogger<ParsedEventDispatcher> logger) : BackgroundService
{
    private sealed class TenantRun
    {
        public Task Task = Task.CompletedTask;
        public long NotBefore;
        public int Failures;
    }

    private readonly EventPublishingOptions _options = options.Value;
    private readonly Dictionary<string, TenantRun> _runs = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The tenants whose BRS has a use for the events: with a parser database and the Scanner interface.</summary>
    public static bool Publishes(TenantInfo tenant)
    {
        var interfaces = tenant.TenantInterfaces ?? [];
        return interfaces.Any(i => i.Settings.Any(s => string.Equals(s.Key, TenantInterfaceSettingConst.TextParserConnectionStringKey, StringComparison.OrdinalIgnoreCase)))
            && interfaces.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.ScannerInterfaceCodeKey, StringComparison.OrdinalIgnoreCase));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!publisher.IsConfigured)
        {
            logger.LogWarning("No 'rabbitmq' connection is configured, so parsed events are not published; they stay in the parser database.");
            return;
        }

        var poll = _options.PollInterval > TimeSpan.Zero ? _options.PollInterval : TimeSpan.FromSeconds(1);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    foreach (var tenant in (await tenantStore.GetActiveTenantsAsync(stoppingToken)).Where(Publishes))
                    {
                        if (!_runs.TryGetValue(tenant.Id, out var run))
                            _runs[tenant.Id] = run = new TenantRun();
                        if (run.Task.IsCompleted && Environment.TickCount64 >= run.NotBefore)
                            run.Task = RunAsync(tenant, run, stoppingToken);
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError("Reading the tenants to publish for failed: {Error}. {Stack}", InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
                }

                await Task.Delay(poll, stoppingToken);
            }
        }
        finally
        {
            await Task.WhenAll(_runs.Values.Select(r => r.Task)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task RunAsync(TenantInfo tenant, TenantRun run, CancellationToken ct)
    {
        await Task.Yield();
        using var tenantScope = logger.BeginTenantScope(tenant.Id);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
            var published = await scope.ServiceProvider.GetRequiredService<ParsedEventOutbox>().PublishAsync(tenant.Id, _options.BatchSize, ct);
            if (published > 0)
                logger.LogInformation("Tenant {TenantId}: published {Count} parsed event(s).", tenant.Id, published);
            if (run.Failures > 0)
                logger.LogInformation("Tenant {TenantId}: publishing works again.", tenant.Id);
            run.Failures = 0;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            run.Failures++;
            var wait = TimeSpan.FromSeconds(Math.Min(_options.MaxBackoff.TotalSeconds, Math.Pow(2, Math.Min(run.Failures, 10))));
            run.NotBefore = Environment.TickCount64 + (long)wait.TotalMilliseconds;
            logger.LogWarning("Tenant {TenantId}: publishing parsed events failed; they are kept and tried again in {Seconds} seconds: {Error}.",
                tenant.Id, wait.TotalSeconds, InboxErrors.Describe(ex));
        }
    }
}
