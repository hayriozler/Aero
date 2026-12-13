using Aero.Fids.Application;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Web.Boards;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

namespace Aero.Fids.Web.BackgroundServices;

internal sealed class FlightUpdatesConsumer(
    IConnection connection, IFlightBoardStore store, IFieldMappingRegistry fieldMappings,
    IStatusMappingRegistry statusMappings, IReferenceDataStore referenceData,
    IHubContext<BoardHub> hub, ITenantTimeZones timeZones, BoardPublisher publisher, ILogger<FlightUpdatesConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(ExchangeNames.Flights, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueNames.AeroFidsFlightUpdates, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(QueueNames.AeroFidsFlightUpdates, ExchangeNames.Flights, routingKey: "#", cancellationToken: stoppingToken);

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

        await channel.BasicConsumeAsync(QueueNames.AeroFidsFlightUpdates, autoAck: false, consumer, cancellationToken: stoppingToken);
        stoppingToken.Register(channel.Dispose);
    }

    internal async Task ApplyAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var tenantId = MessageTenant.Read(ea.BasicProperties);
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            logger.LogWarning("Dropping flight update with no 'tenant' header; routing key {RoutingKey}.", ea.RoutingKey);
            return;
        }

        using var tenantScope = logger.BeginTenantScope(tenantId);
        using var document = JsonDocument.Parse(ea.Body);
        var mapper = await fieldMappings.GetMapperAsync(tenantId, ct);
        var statusMapper = await statusMappings.GetMapperAsync(tenantId, ct);
        timeZones.Set(tenantId, mapper.ReadTenantTimeZone(document.RootElement));
        var mapped = mapper.Map(document.RootElement, statusMapper);
        if (mapped is null)
        {
            logger.LogWarning(
                "Could not map flight update for tenant {TenantId} to a FidsFlight — check its field mapping; routing key {RoutingKey}.",
                tenantId, ea.RoutingKey);
            return;
        }

        // Without names a flight still shows, with codes; the refresh service fills them in once the data loads.
        await referenceData.EnsureLoadedAsync(tenantId, ct);
        var entry = referenceData.Get(tenantId).Enrich(mapped);

        // Aero Flight publishes "{tenant}.{routing key}".
        var key = ea.RoutingKey.StartsWith(tenantId + ".", StringComparison.Ordinal) ? ea.RoutingKey[(tenantId.Length + 1)..] : ea.RoutingKey;
        if (key is RoutingKeys.Outbound.FlightArrivalDeleted or RoutingKeys.Outbound.FlightDepartureDeleted)
        {
            if (store.Remove(tenantId, entry.FlightType, entry.FlightId, out var removed) && removed is not null)
                await publisher.PublishRemovedAsync(tenantId, [removed], ct);
            return;
        }

        store.TryGetExisting(tenantId, entry.FlightType, entry.FlightId, out var previous);

        // The same filter as the initial load: a flight that does not belong on a board (an earlier day, say) is
        // not stored, and screens that had it are told it is gone.
        if (!store.Apply(tenantId, entry))
        {
            if (previous is not null)
                await publisher.PublishRemovedAsync(tenantId, [previous], ct);
            return;
        }

        await PushBoardAsync(tenantId, entry, ct);
        await PushResourcesAsync(tenantId, mapper, previous, entry, ct);
    }

    private async Task PushBoardAsync(string tenantId, FidsFlight entry, CancellationToken ct)
    {
        var flightListType = entry.FlightType == FlightTypes.Arrival
            ? DisplayClientTypes.ArrivalFlightList
            : DisplayClientTypes.DepartureFlightList;

        var screenFlight = ScreenFlights.From(entry);
        await hub.Clients.Group(BoardGroups.NameForList(tenantId, flightListType)).SendAsync("flightUpdated", screenFlight, ct);
        await hub.Clients.Group(BoardGroups.NameForList(tenantId, DisplayClientTypes.FullFlightList)).SendAsync("flightUpdated", screenFlight, ct);
    }

    private async Task PushResourcesAsync(string tenantId, FlightFieldMapper mapper, FidsFlight? previous, FidsFlight entry, CancellationToken ct)
    {
        await PushResourceKindAsync(tenantId, mapper, previous, entry, ResourceKinds.Gate, ct);
        await PushResourceKindAsync(tenantId, mapper, previous, entry, ResourceKinds.Belt, ct);
        await PushResourceKindAsync(tenantId, mapper, previous, entry, ResourceKinds.Spot, ct);
        if (entry.FlightType == FlightTypes.Departure)
            await PushResourceKindAsync(tenantId, mapper, previous, entry, ResourceKinds.Counter, ct);
    }
    private async Task PushResourceKindAsync(
        string tenantId, FlightFieldMapper mapper, FidsFlight? previous, FidsFlight entry, string kind, CancellationToken ct)
    {
        var codes = entry.Resources.Concat(previous?.Resources ?? [])
            .Where(r => string.Equals(r.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Code)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (codes.Count == 0)
            return;

        bool IsShown(string flightType, string? externalStatus) => mapper.IsResourceShown(kind, flightType, externalStatus);
        var displayType = BoardPublisher.DisplayTypeFor(kind, entry.FlightType);

        foreach (var code in codes)
        {
            var previousItem = ResourceDatasetProjector.ProjectOne(previous, kind, code, IsShown);
            var currentItem = ResourceDatasetProjector.ProjectOne(entry, kind, code, IsShown);
            if (Equals(previousItem, currentItem))
                continue;

            var payload = currentItem ?? new ResourceUnassigned(entry.FlightId, code);
            await hub.Clients.Group(BoardGroups.NameForResource(tenantId, displayType, code))
                .SendAsync(ResourceDatasetProjector.EventNameFor(kind), payload, ct);
        }

        var overviewFlights = kind switch
        {
            ResourceKinds.Counter => store.GetBoard(tenantId, FlightTypes.Departure),
            ResourceKinds.Belt => store.GetBoard(tenantId, entry.FlightType),
            _ => store.GetAll(tenantId),
        };
        var overview = ResourceDatasetProjector.ProjectOverview(kind, overviewFlights, IsShown);
        await hub.Clients.Group(BoardGroups.NameForResourceOverview(tenantId, displayType)).SendAsync("boardSnapshot", overview, ct);
    }
}
