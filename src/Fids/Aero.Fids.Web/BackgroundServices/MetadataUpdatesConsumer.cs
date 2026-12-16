using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Domain.ReferenceData;
using Aero.Fids.Web.Boards;
using Aero.Flight.Contracts.Outbound;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using RabbitMQ.Client;
using System.Text.Json;

namespace Aero.Fids.Web.BackgroundServices;

// Keeps the reference data current from the Flight metadata change messages, and redraws boards when a name changes.
internal sealed class MetadataUpdatesConsumer(
    IConnection connection, IReferenceDataStore referenceData, BoardPublisher publisher, ILogger<MetadataUpdatesConsumer> logger)
    : RabbitMqConsumer(Binding(), logger)
{
    // Aero Flight publishes "{tenant}.{entity}.{operation}".
    private static QueueBinding Binding() => new(QueueNames.AeroFidsMetadataUpdates, ExchangeNames.MetadataEvents,
        [.. ReferenceEntities.All.Select(entity => $"*.{entity.ToLowerInvariant()}.*")]);

    protected override Task<IConnection?> ConnectAsync(CancellationToken ct) => Task.FromResult<IConnection?>(connection);

    protected override async Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct)
    {
        var tenantId = message.TenantId;
        var change = JsonSerializer.Deserialize<MetadataDataChanged>(message.Body.Span);
        if (change is null)
            return true;

        if (!referenceData.Apply(tenantId, change.Entity, change.Operation, change.Code, change.Data))
            return true;

        logger.LogInformation("Applied {Entity} {Code} {Operation} to the reference data of tenant {TenantId}.", change.Entity, change.Code, change.Operation, tenantId);
        if (ReferenceEntities.NamesFlights(change.Entity))
            await publisher.RefreshNamesAsync(tenantId, ct);

        return true;
    }
}
