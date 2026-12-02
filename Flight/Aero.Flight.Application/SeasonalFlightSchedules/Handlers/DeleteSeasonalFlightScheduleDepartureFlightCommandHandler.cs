using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class DeleteSeasonalFlightScheduleDepartureFlightCommandHandler(IFlightDbContext db)
    : ICommandHandler<DeleteSeasonalFlightScheduleDepartureFlightCommand, bool>
{
    public async Task<bool> HandleAsync(DeleteSeasonalFlightScheduleDepartureFlightCommand command, CancellationToken ct)
    {
        var flight = await db.Query<SeasonalFlightScheduleDepartureFlight>().FirstOrDefaultAsync(f => f.Id == command.Id, ct);
        if (flight is null)
            return false;

        db.Remove(flight);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
