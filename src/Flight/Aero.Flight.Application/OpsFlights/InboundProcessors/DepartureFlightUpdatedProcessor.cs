using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Topology;

namespace Aero.Flight.Application.OpsFlights.InboundProcessors;

public sealed class DepartureFlightUpdatedProcessor(IFlightDbContext db, IFlightUpdateService updateService)
    : FlightInboundProcessor<DepartureFlightUpdated>(db)
{
    public override string MessageType => RoutingKeys.Inbound.DepartureFlightUpdated;

    protected override async Task ApplyAsync(DepartureFlightUpdated m, CancellationToken ct)
    {
        var f = await FindDepartureAsync(m.Id, m.FlightNumber, m.Std, ct);
        await updateService.PatchDepartureAsync(f, m, ct);
    }
}
