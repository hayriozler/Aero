using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.SeasonalFlightSchedules.Queries;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;



public sealed class ListSeasonalFlightScheduleArrivalFlightsQueryHandler(IFlightDbContext db)
    : IQueryHandler<ListSeasonalFlightScheduleArrivalFlightsQuery, IReadOnlyList<SeasonalFlightScheduleArrivalFlightResponse>>
{
    public async Task<IReadOnlyList<SeasonalFlightScheduleArrivalFlightResponse>> HandleAsync(ListSeasonalFlightScheduleArrivalFlightsQuery query, CancellationToken ct)
    {
        var items = await db.Query<SeasonalFlightScheduleArrivalFlight>()
            .Include(f => f.Routings)
            .Where(f => query.ScheduleSeasonCode == null || f.ScheduleSeasonCode == query.ScheduleSeasonCode)
            .OrderBy(f => f.Id)
            .ToListAsync(ct);
        return [.. items.Select(SeasonalFlightScheduleArrivalFlightQueryHandlers.ToResponse)];
    }
}

public sealed class GetSeasonalFlightScheduleArrivalFlightQueryHandler(IFlightDbContext db)
    : IQueryHandler<GetSeasonalFlightScheduleArrivalFlightQuery, SeasonalFlightScheduleArrivalFlightResponse?>
{
    public async Task<SeasonalFlightScheduleArrivalFlightResponse?> HandleAsync(GetSeasonalFlightScheduleArrivalFlightQuery query, CancellationToken ct)
    {
        var flight = await db.Query<SeasonalFlightScheduleArrivalFlight>()
            .Include(f => f.Routings)
            .FirstOrDefaultAsync(f => f.Id == query.Id, ct);
        return flight is null ? null : SeasonalFlightScheduleArrivalFlightQueryHandlers.ToResponse(flight);
    }
}

internal static class SeasonalFlightScheduleArrivalFlightQueryHandlers
{
    public static SeasonalFlightScheduleArrivalFlightResponse ToResponse(SeasonalFlightScheduleArrivalFlight f) => new(
        f.Id, f.ScheduleSeasonCode, f.AirlineCode, f.FlightNumber, f.CallSign, f.ScheduleFlightStatusCode,
        f.CountryType, f.AircraftTypeCode, f.OpsDays, f.Frequency, f.IsOverMidnight,
        f.DirectionCode, f.IsTransit, f.Comment,
        f.Sta, f.PeriodBegin, f.PeriodEnd, f.OriginAirportCode, f.LinkedDepartureFlightId,
        [.. f.Routings.Select(r => new SeasonalFlightScheduleRoutingResponse(r.Id, r.AirportCode, r.LegNumber, r.DirectionCode, r.Sta, r.Std))]);
}
