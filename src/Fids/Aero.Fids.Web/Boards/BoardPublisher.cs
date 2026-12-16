using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Domain;
using Microsoft.AspNetCore.SignalR;

namespace Aero.Fids.Web.Boards;

/// <summary>
/// Tells connected screens that flights left the board (evicted, or no longer on a board after an update).
/// List screens get a fresh snapshot, resource screens get an "unassigned" event for each code the flight held,
/// and resource overview screens get a fresh overview snapshot. These are the same messages the live update path sends.
/// </summary>
internal sealed class BoardPublisher(
    IHubContext<BoardHub> hub, IFlightBoardStore store, IFieldMappingRegistry fieldMappings, IReferenceDataStore referenceData,
    ILogger<BoardPublisher> logger)
{
    /// <summary>
    /// Puts the current reference names on every stored flight of the tenant and, when any changed, sends every
    /// screen of the tenant a fresh snapshot.
    /// </summary>
    public async Task RefreshNamesAsync(string tenantId, CancellationToken ct)
    {
        var changed = store.Refresh(tenantId, referenceData.Get(tenantId).Enrich);
        if (changed == 0)
            return;

        logger.LogInformation("Reference names changed on {Count} flights of tenant {TenantId}; sending fresh boards.", changed, tenantId);
        await PublishAllAsync(tenantId, ct);
    }

    /// <summary>
    /// Sends every list, resource and resource overview screen of the tenant a fresh snapshot. With
    /// <paramref name="previous"/>, what the boards held before, a resource screen whose flights are gone gets an empty one.
    /// </summary>
    public async Task PublishAllAsync(string tenantId, CancellationToken ct, IReadOnlyList<FidsFlight>? previous = null)
    {
        var arrivals = store.GetBoard(tenantId, FlightTypes.Arrival);
        var departures = store.GetBoard(tenantId, FlightTypes.Departure);
        var all = store.GetAll(tenantId);

        await hub.Clients.Group(BoardGroups.NameForList(tenantId, DisplayClientTypes.ArrivalFlightList)).SendAsync("boardSnapshot", ScreenFlights.From(arrivals), ct);
        await hub.Clients.Group(BoardGroups.NameForList(tenantId, DisplayClientTypes.DepartureFlightList)).SendAsync("boardSnapshot", ScreenFlights.From(departures), ct);
        await hub.Clients.Group(BoardGroups.NameForList(tenantId, DisplayClientTypes.FullFlightList)).SendAsync("boardSnapshot", ScreenFlights.From(all), ct);

        var mapper = await fieldMappings.GetMapperAsync(tenantId, ct);
        var before = previous ?? [];
        IReadOnlyList<FidsFlight> beforeArrivals = [.. before.Where(f => f.FlightType == FlightTypes.Arrival)];
        IReadOnlyList<FidsFlight> beforeDepartures = [.. before.Where(f => f.FlightType == FlightTypes.Departure)];
        (string DisplayType, string Kind, IReadOnlyList<FidsFlight> Flights, IReadOnlyList<FidsFlight> Before)[] boards =
        [
            (DisplayClientTypes.Gate, ResourceKinds.Gate, all, before),
            (DisplayClientTypes.Spot, ResourceKinds.Spot, all, before),
            (DisplayClientTypes.Counter, ResourceKinds.Counter, departures, beforeDepartures),
            (DisplayClientTypes.ArrivalBelt, ResourceKinds.Belt, arrivals, beforeArrivals),
            (DisplayClientTypes.DepartureBelt, ResourceKinds.Belt, departures, beforeDepartures),
        ];

        foreach (var (displayType, kind, flights, held) in boards)
        {
            bool isShown(string type, string? status) => mapper.IsResourceShown(kind, type, status);
            var codes = flights.Concat(held).SelectMany(f => f.Resources)
                .Where(r => string.Equals(r.Kind, kind, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var code in codes)
            {
                await hub.Clients.Group(BoardGroups.NameForResource(tenantId, displayType, code))
                    .SendAsync("boardSnapshot", ResourceDatasetProjector.ProjectForCode(kind, code, flights, isShown), ct);
            }

            await hub.Clients.Group(BoardGroups.NameForResourceOverview(tenantId, displayType))
                .SendAsync("boardSnapshot", ResourceDatasetProjector.ProjectOverview(kind, flights, isShown), ct);
        }
    }

    public async Task PublishRemovedAsync(string tenantId, IReadOnlyCollection<FidsFlight> removed, CancellationToken ct)
    {
        if (removed.Count == 0)
            return;

        foreach (var flightType in removed.Select(f => f.FlightType).Distinct())
        {
            var listType = flightType == FlightTypes.Arrival ? DisplayClientTypes.ArrivalFlightList : DisplayClientTypes.DepartureFlightList;
            await hub.Clients.Group(BoardGroups.NameForList(tenantId, listType))
                .SendAsync("boardSnapshot", ScreenFlights.From(store.GetBoard(tenantId, flightType)), ct);
        }

        await hub.Clients.Group(BoardGroups.NameForList(tenantId, DisplayClientTypes.FullFlightList))
            .SendAsync("boardSnapshot", ScreenFlights.From(store.GetAll(tenantId)), ct);

        var mapper = await fieldMappings.GetMapperAsync(tenantId, ct);
        var overviews = new HashSet<(string Kind, string FlightType)>();
        foreach (var flight in removed)
        {
            foreach (var resource in flight.Resources)
            {
                // Counters only exist on departures (see FlightFieldMapper).
                if (resource.Kind == ResourceKinds.Counter && flight.FlightType != FlightTypes.Departure)
                    continue;

                var displayType = DisplayTypeFor(resource.Kind, flight.FlightType);
                await hub.Clients.Group(BoardGroups.NameForResource(tenantId, displayType, resource.Code))
                    .SendAsync(ResourceDatasetProjector.EventNameFor(resource.Kind), new ResourceUnassigned(flight.FlightId, resource.Code), ct);
                overviews.Add((resource.Kind, flight.FlightType));
            }
        }

        foreach (var (kind, flightType) in overviews)
        {
            var flights = kind switch
            {
                ResourceKinds.Counter => store.GetBoard(tenantId, FlightTypes.Departure),
                ResourceKinds.Belt => store.GetBoard(tenantId, flightType),
                _ => store.GetAll(tenantId),
            };
            var overview = ResourceDatasetProjector.ProjectOverview(kind, flights, (type, status) => mapper.IsResourceShown(kind, type, status));
            await hub.Clients.Group(BoardGroups.NameForResourceOverview(tenantId, DisplayTypeFor(kind, flightType)))
                .SendAsync("boardSnapshot", overview, ct);
        }
    }

    // ArrivalBelt/DepartureBelt are two DisplayClientTypes sharing one ResourceKinds.Belt — group
    // names key on the DisplayClientType (what a client actually joins), not the kind.
    internal static string DisplayTypeFor(string kind, string flightType) => kind switch
    {
        ResourceKinds.Belt => flightType == FlightTypes.Arrival ? DisplayClientTypes.ArrivalBelt : DisplayClientTypes.DepartureBelt,
        _ => kind,
    };
}
