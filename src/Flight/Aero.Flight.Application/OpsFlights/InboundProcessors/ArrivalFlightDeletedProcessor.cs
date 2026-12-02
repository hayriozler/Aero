using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Application;

namespace Aero.Flight.Application.OpsFlights.InboundProcessors;

// Resolves the flight (id-preferred, FlightNumber+scheduled-time fallback — see FindArrivalAsync),
// then delegates to the same command handler the API's delete endpoint uses, so an external delete
// cascades to the linked turnaround flight, fires rules, and cleans up park positions
// exactly like an operator-initiated delete would.
public sealed class ArrivalFlightDeletedProcessor(IFlightDbContext db, ICommandHandler<DeleteArrivalFlightCommand, bool> deleteHandler)
    : FlightInboundProcessor<FlightDeleted>(db)
{
    public override string MessageType => RoutingKeys.Inbound.ArrivalFlightDeleted;

    protected override async Task ApplyAsync(FlightDeleted m, CancellationToken ct)
    {
        var f = await FindArrivalAsync(m.Id, m.FlightNumber, m.Scheduled, ct);
        await deleteHandler.HandleAsync(new DeleteArrivalFlightCommand(f.Id, m.DeleteLinkedFlight), ct);
    }
}
