using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;




public sealed class CreateSeasonalFlightScheduleDepartureFlightCommandHandler(IFlightDbContext db, IFlightCountryTypeResolver countryTypeResolver)
    : ICommandHandler<CreateSeasonalFlightScheduleDepartureFlightCommand, SeasonalFlightScheduleDepartureFlightResponse>
{
    public async Task<SeasonalFlightScheduleDepartureFlightResponse> HandleAsync(CreateSeasonalFlightScheduleDepartureFlightCommand command, CancellationToken ct)
    {
        var countryType = await CountryTypeOfAsync(countryTypeResolver, command.Request, ct);
        var flight = Build(SeasonalFlightScheduleDepartureFlight.Create(
            command.Request.ScheduleSeasonCode, command.Request.AirlineCode, command.Request.FlightNumber,
            command.Request.Std, command.Request.PeriodBegin, command.Request.PeriodEnd, command.Request.DestinationAirportCode, countryType),
            command.Request, countryType);

        db.Add(flight);
        await db.SaveChangesAsync(ct);
        return SeasonalFlightScheduleDepartureFlightQueryHandlers.ToResponse(flight);
    }

    // The same calculation as for flights, from the route as it is now.
    internal static Task<string> CountryTypeOfAsync(IFlightCountryTypeResolver resolver, SeasonalFlightScheduleDepartureFlightRequest r, CancellationToken ct)
    {
        var (first, second) = RouteAirports.Fill(r.DestinationAirportCode, r.NextAirportCode, "final destination", "next airport");
        return resolver.ResolveAsync([first, second], ct);
    }

    internal static SeasonalFlightScheduleDepartureFlight Build(SeasonalFlightScheduleDepartureFlight flight, SeasonalFlightScheduleDepartureFlightRequest r, string countryType)
    {
        flight.UpdateDestination(r.DestinationAirportCode, r.NextAirportCode);
        flight.UpdateCallSign(r.CallSign);
        flight.UpdateStatus(r.ScheduleFlightStatusCode);
        flight.UpdateCountryType(countryType);
        flight.UpdateAircraftType(r.AircraftTypeCode);
        flight.UpdateOperationalDays(r.OpsDays ?? string.Empty, r.Frequency, r.IsOverMidnight);
        flight.UpdateDirection(r.DirectionCode, r.IsTransit);
        flight.UpdateComment(r.Comment);
        return flight;
    }
}
