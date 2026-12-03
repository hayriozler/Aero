using Aero.Flight.Application.Interfaces;
using Aero.Flight.Contracts.Responses.Flights;
using Aero.Flight.Domain.Ops;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights.Queries;

public sealed class GetDepartureFlightDetailQueryHandler(IFlightDbContext db)
    : IQueryHandler<GetDepartureFlightDetailQuery, DepartureFlightDetail?>
{
    public async Task<DepartureFlightDetail?> HandleAsync(GetDepartureFlightDetailQuery query, CancellationToken ct)
    {
        var f = await db.Query<DepartureFlight>().Include(x => x.Routings).FirstOrDefaultAsync(x => x.Id == query.Id, ct);
        if (f is null) return null;

        return new DepartureFlightDetail(
            f.Id, f.AirlineCode, f.FlightNumber, f.CallSign, f.CodeshareNumber, f.FlightTypeCode,
            f.Status, f.AircraftCode, f.AircraftTypeCode, f.OperatingAirlineCode, f.TerminalCode,
            f.HandlingAgentCode, f.Comment,
            f.Gates, f.GateStatusCode, f.ParkPositionCode, f.CurrentParkPositionCode,
            f.IsGeneralAviation,
            f.CancellationDateTime, f.LoadInfo.PaxTotal,
            f.ArrivalFlightId, f.Std, f.Etd, f.Atd, f.OffBlock, f.TakeOff, f.FlightDate,
            f.DestinationAirportCode, f.RoutingSummary, f.Counters, f.CounterStatusCode,
            f.GateBegin, f.GateEnd, f.CountryType,
            new FlightLoadInfoResponse(
                f.LoadInfo.PaxTransit, f.LoadInfo.PaxAssistanceRequired, f.LoadInfo.Pax1, f.LoadInfo.Pax2, f.LoadInfo.Pax3,
                f.LoadInfo.CrewNumber, f.LoadInfo.CrewCockpit,
                f.LoadInfo.BaggageWeight, f.LoadInfo.BaggageTotal, f.LoadInfo.CargoWeight, f.LoadInfo.MailWeight,
                f.LoadInfo.TotalWeight, f.LoadInfo.EquipmentWeight, f.LoadInfo.CabinLuggage));
    }
}
