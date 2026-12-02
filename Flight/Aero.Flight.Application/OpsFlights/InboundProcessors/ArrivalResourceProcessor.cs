using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Ops.Resources;

namespace Aero.Flight.Application.OpsFlights.InboundProcessors;

public sealed class ArrivalResourceProcessor(
    IFlightDbContext db, IFlightResourceService<OpsArrivalGate> gateService, IFlightResourceService<OpsArrivalBelt> beltService)
    : FlightInboundProcessor<FlightResourceMessage>(db)
{
    public override string MessageType => RoutingKeys.Inbound.ArrivalResourceChanged;

    protected override async Task ApplyAsync(FlightResourceMessage m, CancellationToken ct)
    {
        var flight = await FindArrivalAsync(m.Id, m.FlightNumber, m.Scheduled, ct);

        switch (m.ResourceKind)
        {
            case "Gate":
                await ApplyResourceMessageAsync(gateService, flight.Id, m.ResourceKind, m.Resources, ct);
                break;
            case "Belt":
                await ApplyResourceMessageAsync(beltService, flight.Id, m.ResourceKind, m.Resources, ct);
                break;
            default:
                throw new InvalidOperationException($"Unsupported arrival resource kind '{m.ResourceKind}'.");
        }
    }
}
