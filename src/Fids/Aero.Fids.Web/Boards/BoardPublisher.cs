using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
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
internal sealed class BoardPublisher(IHubContext<BoardHub> hub, IFlightBoardStore store, IFieldMappingRegistry fieldMappings)
{
    public async Task PublishRemovedAsync(string tenantId, IReadOnlyCollection<FidsFlight> removed, CancellationToken ct)
    {
        if (removed.Count == 0)
            return;

        foreach (var flightType in removed.Select(f => f.FlightType).Distinct())
        {
            var listType = flightType == FlightTypes.Arrival ? DisplayClientTypes.ArrivalFlightList : DisplayClientTypes.DepartureFlightList;
            await hub.Clients.Group(BoardGroups.NameForList(tenantId, listType))
                .SendAsync("boardSnapshot", store.GetBoard(tenantId, flightType), ct);
        }

        await hub.Clients.Group(BoardGroups.NameForList(tenantId, DisplayClientTypes.FullFlightList))
            .SendAsync("boardSnapshot", store.GetAll(tenantId), ct);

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
