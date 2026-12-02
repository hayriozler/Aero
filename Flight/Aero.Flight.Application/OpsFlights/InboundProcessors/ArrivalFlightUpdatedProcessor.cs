using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Topology;

namespace Aero.Flight.Application.OpsFlights.InboundProcessors;

public sealed class ArrivalFlightUpdatedProcessor(IFlightDbContext db, IFlightUpdateService updateService)
    : FlightInboundProcessor<ArrivalFlightUpdated>(db)
{
    public override string MessageType => RoutingKeys.Inbound.ArrivalFlightUpdated;

    protected override async Task ApplyAsync(ArrivalFlightUpdated m, CancellationToken ct)
    {
        var f = await FindArrivalAsync(m.Id, m.FlightNumber, m.Sta, ct);
        await updateService.PatchArrivalAsync(f, m, ct);
    }
}
