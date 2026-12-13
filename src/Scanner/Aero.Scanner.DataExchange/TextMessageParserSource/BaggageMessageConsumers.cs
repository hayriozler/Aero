using Aero.Shared.Messaging;
using RabbitMQ.Client;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// Keeps one <see cref="BaggageMessageConsumer"/> running for every tenant that has the text parser and scanner interfaces,
/// each with its own channel and queues, so one tenant's failure or backlog does not touch another. Tenants are looked at
/// again every minute. A tenant's queue exists only from then on; until then the parser keeps its events.
/// </summary>
internal sealed class BaggageMessageConsumers(
    IServiceProvider services, TextMessageParserTenantScopes scopes, ILoggerFactory loggers, ILogger<BaggageMessageConsumers> logger)
    : BackgroundService
{
    private static readonly TimeSpan _lookEvery = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, BaggageMessageConsumer> _consumers = [with(StringComparer.OrdinalIgnoreCase)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IConnection)))
        {
            logger.LogWarning("No 'rabbitmq' connection is configured, so baggage and flight events of the Text Message Parser are not received.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await UpdateAsync(await scopes.EnabledTenantIdsAsync(stoppingToken), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Reading the tenants for the parser messages failed: {Error}. {Stack}", InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
                // The catalog may not be there yet just after start.
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }

            await Task.Delay(_lookEvery, stoppingToken);
        }
    }

    private async Task UpdateAsync(IReadOnlyList<string> tenantIds, CancellationToken ct)
    {
        foreach (var gone in _consumers.Keys.Except(tenantIds, StringComparer.OrdinalIgnoreCase).ToList())
        {
            await StopAsync(_consumers[gone], ct);
            _consumers.Remove(gone);
        }

        foreach (var tenantId in tenantIds.Where(id => !_consumers.ContainsKey(id)))
        {
            var consumer = new BaggageMessageConsumer(tenantId, services.GetService<IConnection>, scopes,
                loggers.CreateLogger<BaggageMessageConsumer>());
            _consumers[tenantId] = consumer;
            await consumer.StartAsync(ct);
            logger.LogInformation("Receiving the parser events of tenant {TenantId}.", tenantId);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await Task.WhenAll(_consumers.Values.Select(c => StopAsync(c, cancellationToken)));
        _consumers.Clear();
    }

    private async Task StopAsync(BaggageMessageConsumer consumer, CancellationToken ct)
    {
        try
        {
            await consumer.StopAsync(ct);
            consumer.Dispose();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Stopping a parser message consumer failed: {Error}.", InboxErrors.Describe(ex));
        }
    }
}
