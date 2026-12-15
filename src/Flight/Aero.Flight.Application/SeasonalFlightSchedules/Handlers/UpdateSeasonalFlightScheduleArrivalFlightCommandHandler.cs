using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class UpdateSeasonalFlightScheduleArrivalFlightCommandHandler(IFlightDbContext db, IFlightCountryTypeResolver countryTypeResolver)
    : ICommandHandler<UpdateSeasonalFlightScheduleArrivalFlightCommand, SeasonalFlightScheduleArrivalFlightResponse?>
{
    public async Task<SeasonalFlightScheduleArrivalFlightResponse?> HandleAsync(UpdateSeasonalFlightScheduleArrivalFlightCommand command, CancellationToken ct)
    {
        var flight = await db.Query<SeasonalFlightScheduleArrivalFlight>()
            .FirstOrDefaultAsync(f => f.Id == command.Id, ct);
        if (flight is null)
            return null;

        var r = command.Request;
        flight.UpdateSta(r.Sta);
        flight.UpdatePeriod(r.PeriodBegin, r.PeriodEnd);
        CreateSeasonalFlightScheduleArrivalFlightCommandHandler.Build(flight, r,
            await CreateSeasonalFlightScheduleArrivalFlightCommandHandler.CountryTypeOfAsync(countryTypeResolver, r, ct));

        await db.SaveChangesAsync(ct);
        return SeasonalFlightScheduleArrivalFlightQueryHandlers.ToResponse(flight);
    }
}
