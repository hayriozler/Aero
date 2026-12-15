using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Handlers;

public sealed class CreateSeasonalFlightScheduleArrivalFlightCommandHandler(IFlightDbContext db, IFlightCountryTypeResolver countryTypeResolver)
    : ICommandHandler<CreateSeasonalFlightScheduleArrivalFlightCommand, SeasonalFlightScheduleArrivalFlightResponse>
{
    public async Task<SeasonalFlightScheduleArrivalFlightResponse> HandleAsync(CreateSeasonalFlightScheduleArrivalFlightCommand command, CancellationToken ct)
    {
        var countryType = await CountryTypeOfAsync(countryTypeResolver, command.Request, ct);
        var flight = Build(SeasonalFlightScheduleArrivalFlight.Create(
            command.Request.ScheduleSeasonCode, command.Request.AirlineCode, command.Request.FlightNumber,
            command.Request.Sta, command.Request.PeriodBegin, command.Request.PeriodEnd, command.Request.OriginAirportCode, countryType),
            command.Request, countryType);

        db.Add(flight);
        await db.SaveChangesAsync(ct);
        return SeasonalFlightScheduleArrivalFlightQueryHandlers.ToResponse(flight);
    }

    // The same calculation as for flights, from the route as it is now.
    internal static Task<string> CountryTypeOfAsync(IFlightCountryTypeResolver resolver, SeasonalFlightScheduleArrivalFlightRequest r, CancellationToken ct)
    {
        var (first, second) = RouteAirports.Fill(r.OriginAirportCode, r.PreviousAirportCode, "origin", "previous airport");
        return resolver.ResolveAsync([first, second], ct);
    }

    internal static SeasonalFlightScheduleArrivalFlight Build(SeasonalFlightScheduleArrivalFlight flight, SeasonalFlightScheduleArrivalFlightRequest r, string countryType)
    {
        flight.UpdateOrigin(r.OriginAirportCode, r.PreviousAirportCode);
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
