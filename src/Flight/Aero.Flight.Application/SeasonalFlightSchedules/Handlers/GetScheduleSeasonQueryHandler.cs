using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.SeasonalFlightSchedules.Queries;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class GetScheduleSeasonQueryHandler(IFlightDbContext db)
    : IQueryHandler<GetScheduleSeasonQuery, ScheduleSeasonResponse?>
{
    public async Task<ScheduleSeasonResponse?> HandleAsync(GetScheduleSeasonQuery query, CancellationToken ct)
    {
        var season = await db.FindAsync<ScheduleSeason>(query.Code, ct);
        return season is null ? null : new ScheduleSeasonResponse(season.Id, season.Description, season.BeginDate, season.EndDate);
    }
}
