using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.SeasonalFlightSchedules.Queries;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class ListSeasonalFlightScheduleDepartureFlightsQueryHandler(IFlightDbContext db)
    : IQueryHandler<ListSeasonalFlightScheduleDepartureFlightsQuery, IReadOnlyList<SeasonalFlightScheduleDepartureFlightResponse>>
{
    public async Task<IReadOnlyList<SeasonalFlightScheduleDepartureFlightResponse>> HandleAsync(ListSeasonalFlightScheduleDepartureFlightsQuery query, CancellationToken ct)
    {
        var items = await db.Query<SeasonalFlightScheduleDepartureFlight>()
            .Include(f => f.Routings)
            .Where(f => query.ScheduleSeasonCode == null || f.ScheduleSeasonCode == query.ScheduleSeasonCode)
            .OrderBy(f => f.Id)
            .ToListAsync(ct);
        return [.. items.Select(SeasonalFlightScheduleDepartureFlightQueryHandlers.ToResponse)];
    }
}

public sealed class GetSeasonalFlightScheduleDepartureFlightQueryHandler(IFlightDbContext db)
    : IQueryHandler<GetSeasonalFlightScheduleDepartureFlightQuery, SeasonalFlightScheduleDepartureFlightResponse?>
{
    public async Task<SeasonalFlightScheduleDepartureFlightResponse?> HandleAsync(GetSeasonalFlightScheduleDepartureFlightQuery query, CancellationToken ct)
    {
        var flight = await db.Query<SeasonalFlightScheduleDepartureFlight>()
            .Include(f => f.Routings)
            .FirstOrDefaultAsync(f => f.Id == query.Id, ct);
        return flight is null ? null : SeasonalFlightScheduleDepartureFlightQueryHandlers.ToResponse(flight);
    }
}

internal static class SeasonalFlightScheduleDepartureFlightQueryHandlers
{
    public static SeasonalFlightScheduleDepartureFlightResponse ToResponse(SeasonalFlightScheduleDepartureFlight f) => new(
        f.Id, f.ScheduleSeasonCode, f.AirlineCode, f.FlightNumber, f.CallSign, f.ScheduleFlightStatusCode,
        f.CountryType, f.AircraftTypeCode, f.OpsDays, f.Frequency, f.IsOverMidnight,
        f.DirectionCode, f.IsTransit, f.Comment,
        f.Std, f.Ptd, f.PeriodBegin, f.PeriodEnd, f.DestinationAirportCode, f.LinkedArrivalFlightId,
        [.. f.Routings.Select(r => new SeasonalFlightScheduleRoutingResponse(r.Id, r.AirportCode, r.LegNumber, r.DirectionCode, r.Sta, r.Std))]);
}
