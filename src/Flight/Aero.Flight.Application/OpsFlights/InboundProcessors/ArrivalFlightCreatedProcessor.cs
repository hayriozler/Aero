using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Topology;
using Microsoft.Extensions.Logging;

namespace Aero.Flight.Application.OpsFlights.InboundProcessors;

public sealed class ArrivalFlightCreatedProcessor(
    IFlightDbContext db, IFlightCreationService creationService, ILogger<ArrivalFlightCreatedProcessor> logger)
    : FlightInboundProcessor<ArrivalFlightCreated>(db)
{
    public override string MessageType => RoutingKeys.Inbound.ArrivalFlightCreated;

    protected override async Task ApplyAsync(ArrivalFlightCreated m, CancellationToken ct)
    {
        var input = new ArrivalFlightCreationInput(
            m.AirlineCode, m.FlightNumber, m.Sta, m.OriginAirportCode,
            FlightTypeCode: m.FlightTypeCode,
            StatusCode: m.StatusCode,
            CallSign: m.Callsign,
            CodeshareNumber: m.CodeshareNumber,
            Codeshares: m.Codeshares?.Select(cs => (cs.AirlineCode, cs.FlightNumber)).ToList(),
            AircraftCode: m.AircraftCode,
            AircraftTypeCode: m.AircraftTypeCode,
            OperatingAirlineCode: m.OperatingAirlineCode,
            TerminalCode: m.TerminalCode,
            PaxTotal: m.PaxTotal);

        var (outcome, _) = await creationService.CreateArrivalAsync(input, ct);
        if (outcome != CreateFlightOutcome.Created)
            logger.LogWarning("Inbound arrival create of {Airline}{FlightNumber} on {Date} was rejected: {Outcome}.",
                m.AirlineCode, m.FlightNumber, DateOnly.FromDateTime(m.Sta.Date), outcome);
    }
}
