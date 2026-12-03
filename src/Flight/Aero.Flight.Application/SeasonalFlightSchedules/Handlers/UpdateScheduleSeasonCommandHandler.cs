using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class UpdateScheduleSeasonCommandHandler(IFlightDbContext db)
    : ICommandHandler<UpdateScheduleSeasonCommand, ScheduleSeasonResponse?>
{
    public async Task<ScheduleSeasonResponse?> HandleAsync(UpdateScheduleSeasonCommand command, CancellationToken ct)
    {
        var season = await db.FindAsync<ScheduleSeason>(command.Code, ct);
        if (season is null)
            return null;

        var r = command.Request;
        season.UpdateDates(r.BeginDate, r.EndDate);
        if (r.Description is not null)
            season.UpdateDescription(r.Description);
        await db.SaveChangesAsync(ct);
        return new ScheduleSeasonResponse(season.Id, season.Description, season.BeginDate, season.EndDate);
    }
}
