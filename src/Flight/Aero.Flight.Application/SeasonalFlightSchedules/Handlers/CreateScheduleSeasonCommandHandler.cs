using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Application.Interfaces;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class CreateScheduleSeasonCommandHandler(IFlightDbContext db)
    : ICommandHandler<CreateScheduleSeasonCommand, ScheduleSeasonResponse>
{
    public async Task<ScheduleSeasonResponse> HandleAsync(CreateScheduleSeasonCommand command, CancellationToken ct)
    {
        var r = command.Request;
        var season = ScheduleSeason.Create(r.Code, r.BeginDate, r.EndDate, r.Description);
        db.Add(season);
        await db.SaveChangesAsync(ct);
        return new ScheduleSeasonResponse(season.Id, season.Description, season.BeginDate, season.EndDate);
    }
}
