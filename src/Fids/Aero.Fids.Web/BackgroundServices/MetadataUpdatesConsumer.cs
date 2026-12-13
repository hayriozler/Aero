using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Domain.ReferenceData;
using Aero.Fids.Web.Boards;
using Aero.Flight.Contracts.Outbound;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Application.Tenancy;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

namespace Aero.Fids.Web.BackgroundServices;

// Keeps the reference data current from the Flight metadata change messages, and redraws boards when a name changes.
internal sealed class MetadataUpdatesConsumer(
    IConnection connection, IReferenceDataStore referenceData, BoardPublisher publisher, ILogger<MetadataUpdatesConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(ExchangeNames.Metadata, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueNames.AeroFidsMetadataUpdates, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        // Aero Flight publishes "{tenant}.{entity}.{operation}".
        foreach (var entity in ReferenceEntities.All)
        {
            await channel.QueueBindAsync(
                QueueNames.AeroFidsMetadataUpdates, ExchangeNames.Metadata, routingKey: $"*.{entity.ToLowerInvariant()}.*", cancellationToken: stoppingToken);
        }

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
                logger.LogError(ex, "Failed to process metadata change with routing key {RoutingKey}.", ea.RoutingKey);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(QueueNames.AeroFidsMetadataUpdates, autoAck: false, consumer, cancellationToken: stoppingToken);
        stoppingToken.Register(channel.Dispose);
    }

    private async Task ApplyAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var tenantId = MessageTenant.Read(ea.BasicProperties);
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            logger.LogWarning("Dropping metadata change with no 'tenant' header; routing key {RoutingKey}.", ea.RoutingKey);
            return;
        }

        using var tenantScope = logger.BeginTenantScope(tenantId);
        var change = JsonSerializer.Deserialize<MetadataDataChanged>(ea.Body.Span);
        if (change is null)
            return;

        if (!referenceData.Apply(tenantId, change.Entity, change.Operation, change.Code, change.Data))
            return;

        logger.LogInformation("Applied {Entity} {Code} {Operation} to the reference data of tenant {TenantId}.", change.Entity, change.Code, change.Operation, tenantId);
        if (ReferenceEntities.NamesFlights(change.Entity))
            await publisher.RefreshNamesAsync(tenantId, ct);
    }
}
