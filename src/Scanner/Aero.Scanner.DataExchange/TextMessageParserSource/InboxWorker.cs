using Aero.Scanner.DataExchange.Monitoring;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Messaging;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// Works through the inbox of every Scanner tenant and deletes old messages once a day. It runs whatever the pull settings say, so
/// that messages that were already accepted (and acknowledged at the parser) are still applied.
/// </summary>
internal sealed class InboxWorker(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, InboxProcessor processor, TimeProvider clock,
    IOptions<InboxWorkerOptions> workerOptions, IOptions<InboxOptions> inboxOptions, InboxMetrics metrics,
    ILogger<InboxWorker> logger) : BackgroundService
{
    private static readonly TimeSpan _purgeEvery = TimeSpan.FromDays(1);
    private static readonly TimeSpan _maxBackoff = TimeSpan.FromMinutes(5);

    private sealed record TenantState(DateTimeOffset NextPurge, DateTimeOffset NotBefore, int Failures);

    private readonly Dictionary<string, TenantState> _tenants = [with(StringComparer.OrdinalIgnoreCase)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(Math.Max(1, workerOptions.Value.PollSeconds));
        // Let the host finish starting before the first round.
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var more = false;
            try
            {
                foreach (var tenant in await tenantStore.GetActiveTenantsAsync(stoppingToken))
                    if (HasScanner(tenant))
                        more |= await RunTenantAsync(tenant, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Reading the tenants for the inbox failed: {Error}. {Stack}", InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
            }

            if (!more)
                await Task.Delay(poll, stoppingToken);
        }
    }

    internal static bool HasScanner(TenantInfo tenant) =>
        (tenant.TenantInterfaces ?? []).Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.ScannerInterfaceCodeKey, StringComparison.OrdinalIgnoreCase));

    // True when the run stopped at its limit, so there is probably more to do at once.
    private async Task<bool> RunTenantAsync(TenantInfo tenant, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var state = _tenants.GetValueOrDefault(tenant.Id) ?? new TenantState(now, now, 0);
        if (now < state.NotBefore)
            return false;

        ValueTask<AsyncServiceScope> CreateScope(CancellationToken _)
        {
            var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
            return ValueTask.FromResult(scope);
        }

        try
        {
            if (now >= state.NextPurge)
            {
                await using var scope = await CreateScope(ct);
                var purged = await scope.ServiceProvider.GetRequiredService<IInboxStore>().PurgeAsync(now, ct);
                if (purged > 0)
                    logger.LogInformation("Tenant {TenantId}: deleted {Count} old inbox message(s).", tenant.Id, purged);
                state = state with { NextPurge = now + _purgeEvery };
            }

            var run = await processor.ProcessAsync(CreateScope, ct);
            metrics.Handled(tenant.Id, run);
            if (run.Total > 0)
                logger.LogInformation(
                    "Tenant {TenantId}: inbox: {Processed} applied, {Skipped} skipped, {Waiting} waiting for their flight or bag, {Expired} expired, {Failed} failed, {Dead} dead.",
                    tenant.Id, run.Processed, run.Skipped, run.Waiting, run.Expired, run.Failed, run.Dead);
            _tenants[tenant.Id] = state with { Failures = 0 };
            return run.Total >= inboxOptions.Value.MaxMessagesPerRun;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            var failures = state.Failures + 1;
            var wait = TimeSpan.FromSeconds(Math.Min(_maxBackoff.TotalSeconds, Math.Pow(2, Math.Min(failures, 10))));
            _tenants[tenant.Id] = state with { Failures = failures, NotBefore = now + wait };
            logger.LogError("Tenant {TenantId}: working on the inbox failed; it is tried again in {Seconds} seconds: {Error}. {Stack}",
                tenant.Id, wait.TotalSeconds, InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
            return false;
        }
    }
}
