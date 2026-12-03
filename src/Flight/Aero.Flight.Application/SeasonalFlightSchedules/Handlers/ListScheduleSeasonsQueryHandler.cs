using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.SeasonalFlightSchedules.Queries;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class ListScheduleSeasonsQueryHandler(IFlightDbContext db)
    : IQueryHandler<ListScheduleSeasonsQuery, IReadOnlyList<ScheduleSeasonResponse>>
{
    public async Task<IReadOnlyList<ScheduleSeasonResponse>> HandleAsync(ListScheduleSeasonsQuery query, CancellationToken ct)
    {
        var items = await db.Query<ScheduleSeason>().OrderBy(s => s.Id).ToListAsync(ct);
        return [.. items.Select(s => new ScheduleSeasonResponse(s.Id, s.Description, s.BeginDate, s.EndDate))];
    }
}
