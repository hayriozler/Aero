using System.Text;
using System.Text.Json;
using Aero.Scanner.Application.Flights;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Keeps the flights current from the RabbitMQ flight updates of Aero Flight. It connects only once a tenant uses Aero Flight.
internal sealed class AeroFlightUpdatesConsumer(
    IServiceProvider services, AeroFlightTenantScopes scopes, TimeProvider clock, ILogger<AeroFlightUpdatesConsumer> logger) : BackgroundService
{
    private static readonly TimeSpan _retryAfter = TimeSpan.FromSeconds(30);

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

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                await ApplyAsync(ea, stoppingToken);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to process flight update with routing key {RoutingKey}.", ea.RoutingKey);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(AeroFlightSourceOptions.Queue, autoAck: false, consumer, cancellationToken: stoppingToken);
        stoppingToken.Register(channel.Dispose);
        return true;
    }

    private async Task ApplyAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var tenantId = TenantOf(ea.BasicProperties);
        if (string.IsNullOrWhiteSpace(tenantId))
            return;

        // A tenant that does not use Aero Flight gets nothing from this queue.
        if (await scopes.CreateAsync(tenantId, ct) is not { } scope)
            return;

        await using (scope)
        {
            var sync = scope.ServiceProvider.GetRequiredService<IFlightSyncService>();
            using var document = JsonDocument.Parse(ea.Body);

            if (ea.RoutingKey is AeroFlightSourceOptions.ArrivalDeleted or AeroFlightSourceOptions.DepartureDeleted)
            {
                if (AeroFlightMessageMapper.MapDeleted(document.RootElement) is { } deleted)
                    await sync.RemoveAsync(deleted.Direction, deleted.Id, ct);
                return;
            }

            if (AeroFlightMessageMapper.Map(document.RootElement) is not { } flight)
                return;

            // Flights far from today are not kept: the window is 2 days either side.
            var now = clock.GetUtcNow().UtcDateTime;
            if (Math.Abs((flight.ScheduledUtc - now).TotalDays) > AeroFlightSourceOptions.WindowDays + 1)
                return;

            await sync.ApplyAsync([flight], ct);
        }
    }

    private static string? TenantOf(IReadOnlyBasicProperties? properties)
    {
        if (properties?.Headers is { } headers && headers.TryGetValue(AeroFlightSourceOptions.TenantHeader, out var raw))
            return raw switch { byte[] bytes => Encoding.UTF8.GetString(bytes), string text => text, _ => raw?.ToString() };
        return null;
    }
}
