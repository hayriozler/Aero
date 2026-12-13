using System.Text;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Receives the RabbitMQ flight updates of Aero Flight into the BRS inbox of the tenant, where FlightInboxHandler applies them.
// An update is acknowledged once it is stored. It connects only once a tenant uses Aero Flight.
internal sealed class AeroFlightUpdatesConsumer(
    IServiceProvider services, AeroFlightTenantScopes scopes, TimeProvider clock, ILogger<AeroFlightUpdatesConsumer> logger) : BackgroundService
{
    private static readonly TimeSpan _retryAfter = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _requeueAfter = TimeSpan.FromSeconds(5);

    // The Scanner must start and keep running when RabbitMQ or Aero Flight is not reachable: nothing here may end with an
    // exception (that would stop the host), so every failure is logged and tried again later.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if ((await scopes.EnabledTenantIdsAsync(stoppingToken)).Count == 0)
                    {
                        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                        continue;
                    }

                    if (await StartConsumingAsync(stoppingToken))
                        return;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Could not start receiving Aero Flight updates from RabbitMQ; trying again in {Seconds} seconds.", _retryAfter.TotalSeconds);
                }

                await Task.Delay(_retryAfter, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    // False when it should be tried again; true once the consumer is running (the RabbitMQ client then recovers lost connections itself).
    private async Task<bool> StartConsumingAsync(CancellationToken stoppingToken)
    {
        var connection = services.GetService<IConnection>();
        if (connection is null)
        {
            logger.LogWarning("A tenant uses Aero Flight but no 'rabbitmq' connection is configured, so flight updates are not received; the flights are only loaded at startup.");
            return true;
        }

        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(AeroFlightSourceOptions.Exchange, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(AeroFlightSourceOptions.Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(AeroFlightSourceOptions.Queue, AeroFlightSourceOptions.Exchange, routingKey: "#", cancellationToken: stoppingToken);

        // One update at a time: an update that goes back to the queue is then the next one delivered, so the order is kept.
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                await StoreAsync(ea, stoppingToken);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Storing the flight update with routing key {RoutingKey} failed; it goes back to the queue in {Seconds} seconds: {Error}. {Stack}",
                    ea.RoutingKey, _requeueAfter.TotalSeconds, InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
                await Task.Delay(_requeueAfter, stoppingToken);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(AeroFlightSourceOptions.Queue, autoAck: false, consumer, cancellationToken: stoppingToken);
        stoppingToken.Register(channel.Dispose);
        return true;
    }

    private async Task StoreAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var tenantId = TenantOf(ea.BasicProperties);
        if (string.IsNullOrWhiteSpace(tenantId))
            return;

        // A tenant that does not use Aero Flight gets nothing from this queue.
        if (await scopes.CreateAsync(tenantId, ct) is not { } scope)
            return;

        await using (scope)
        {
            // Without a BRS database there is nowhere to keep it, and sending it back would hold up the queue for every tenant.
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            if (await tenant.GetSettingValueAsync(TenantInterfaceSettingConst.ScannerConnectionStringKey, ct) is null)
            {
                logger.LogWarning("Tenant {TenantId} uses Aero Flight but has no BRS database; the flight update is dropped.", tenantId);
                return;
            }

            var inbox = scope.ServiceProvider.GetRequiredService<IInboxStore>();
            await inbox.AcceptAsync(FlightEnvelopes.Source, FlightEnvelopes.For(tenantId, ea.RoutingKey, ea.Body, clock.GetUtcNow()), ct);
        }
    }

    private static string? TenantOf(IReadOnlyBasicProperties? properties)
    {
        if (properties?.Headers is { } headers && headers.TryGetValue(AeroFlightSourceOptions.TenantHeader, out var raw))
            return raw switch { byte[] bytes => Encoding.UTF8.GetString(bytes), string text => text, _ => raw?.ToString() };
        return null;
    }
}
