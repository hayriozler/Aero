using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class UpdateSeasonalFlightScheduleDepartureFlightCommandHandler(IFlightDbContext db, IFlightCountryTypeResolver countryTypeResolver)
    : ICommandHandler<UpdateSeasonalFlightScheduleDepartureFlightCommand, SeasonalFlightScheduleDepartureFlightResponse?>
{
    public async Task<SeasonalFlightScheduleDepartureFlightResponse?> HandleAsync(UpdateSeasonalFlightScheduleDepartureFlightCommand command, CancellationToken ct)
    {
        var flight = await db.Query<SeasonalFlightScheduleDepartureFlight>()
            .FirstOrDefaultAsync(f => f.Id == command.Id, ct);
        if (flight is null)
            return null;

        var r = command.Request;
        flight.UpdateStd(r.Std, r.Ptd);
        flight.UpdatePeriod(r.PeriodBegin, r.PeriodEnd);
        CreateSeasonalFlightScheduleDepartureFlightCommandHandler.Build(flight, r,
            await CreateSeasonalFlightScheduleDepartureFlightCommandHandler.CountryTypeOfAsync(countryTypeResolver, r, ct));

        await db.SaveChangesAsync(ct);
        return SeasonalFlightScheduleDepartureFlightQueryHandlers.ToResponse(flight);
    }
}
