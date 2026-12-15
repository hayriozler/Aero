using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.SeasonalFlightSchedules.Commands;
using Aero.Flight.Application.SeasonalFlightSchedules.Handlers;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Contracts.SeasonalFlightSchedules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using static Aero.Flight.Tests.FlightServices;

namespace Aero.Flight.Tests;

// AYT is domestic (D), LHR and JFK international (I, worse), so the worst airport of the route decides.
public class CountryTypeRequiredTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_flight_cannot_exist_without_a_country_type()
    {
        Assert.Throws<ArgumentException>(() => ArrivalFlight.Create("TK", "100", _noon, "LHR", ""));
        Assert.Throws<ArgumentException>(() => DepartureFlight.Create("TK", "101", _noon, "LHR", " "));
        var flight = ArrivalFlight.Create("TK", "100", _noon, "LHR", "I");
        Assert.Throws<ArgumentException>(() => flight.UpdateCountryType(""));
        Assert.Equal("I", flight.CountryType);
    }

    [Fact]
    public async Task A_created_flight_gets_the_country_type_of_its_route()
    {
        await using var context = await ContextAsync(nameof(A_created_flight_gets_the_country_type_of_its_route));

        var (_, arrival) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "AYT", PreviousAirportCode: "JFK"), Ct);
        var (_, departure) = await Creation(context).CreateDepartureAsync(new DepartureFlightCreationInput("TK", "101", _noon.AddHours(2), "AYT"), Ct);

        Assert.Equal(("I", "D"), (arrival!.CountryType, departure!.CountryType));
    }

    [Fact]
    public async Task Changing_the_origin_or_previous_airport_of_an_arrival_recomputes_it()
    {
        await using var context = await ContextAsync(nameof(Changing_the_origin_or_previous_airport_of_an_arrival_recomputes_it));
        var (_, flight) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "AYT"), Ct);
        Assert.Equal("D", flight!.CountryType);

        await Update(context).ReplaceArrivalAsync(flight.Id, Arrival(origin: "AYT", previous: "LHR"), Ct);
        Assert.Equal("I", flight.CountryType);

        await Update(context).ReplaceArrivalAsync(flight.Id, Arrival(origin: "AYT", previous: "AYT"), Ct);
        Assert.Equal("D", flight.CountryType);

        await Update(context).ReplaceArrivalAsync(flight.Id, Arrival(origin: "JFK", previous: "AYT"), Ct);
        Assert.Equal("I", flight.CountryType);
    }

    [Fact]
    public async Task Changing_the_destination_or_next_airport_of_a_departure_recomputes_it()
    {
        await using var context = await ContextAsync(nameof(Changing_the_destination_or_next_airport_of_a_departure_recomputes_it));
        var (_, flight) = await Creation(context).CreateDepartureAsync(new DepartureFlightCreationInput("TK", "101", _noon, "AYT"), Ct);
        Assert.Equal("D", flight!.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, Departure(destination: "AYT", next: "JFK"), Ct);
        Assert.Equal("I", flight.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, Departure(destination: "AYT", next: "AYT"), Ct);
        Assert.Equal("D", flight.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, Departure(destination: "LHR", next: "AYT"), Ct);
        Assert.Equal("I", flight.CountryType);
    }

    [Fact]
    public async Task An_inbound_update_also_ends_with_the_country_type_of_the_route()
    {
        await using var context = await ContextAsync(nameof(An_inbound_update_also_ends_with_the_country_type_of_the_route));
        var (_, flight) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "AYT"), Ct);
        flight!.UpdateCountryType("I");

        await Update(context).PatchArrivalAsync(flight, new ArrivalFlightUpdated("100", _noon), Ct);

        Assert.Equal("D", flight.CountryType);
    }

    [Fact]
    public async Task A_schedule_flight_gets_and_keeps_the_country_type_of_its_route()
    {
        await using var context = await ContextAsync(nameof(A_schedule_flight_gets_and_keeps_the_country_type_of_its_route));
        var resolver = new FlightCountryTypeResolver(context);

        var arrival = await new CreateSeasonalFlightScheduleArrivalFlightCommandHandler(context, resolver).HandleAsync(
            new CreateSeasonalFlightScheduleArrivalFlightCommand(ScheduleArrival("AYT", null)), Ct);
        var departure = await new CreateSeasonalFlightScheduleDepartureFlightCommandHandler(context, resolver).HandleAsync(
            new CreateSeasonalFlightScheduleDepartureFlightCommand(ScheduleDeparture("AYT", null)), Ct);
        Assert.Equal(("D", "D"), (arrival.CountryType, departure.CountryType));

        var movedArrival = await new UpdateSeasonalFlightScheduleArrivalFlightCommandHandler(context, resolver).HandleAsync(
            new UpdateSeasonalFlightScheduleArrivalFlightCommand(arrival.Id, ScheduleArrival("AYT", "LHR")), Ct);
        var movedDeparture = await new UpdateSeasonalFlightScheduleDepartureFlightCommandHandler(context, resolver).HandleAsync(
            new UpdateSeasonalFlightScheduleDepartureFlightCommand(departure.Id, ScheduleDeparture("AYT", "JFK")), Ct);
        Assert.Equal(("I", "I"), (movedArrival!.CountryType, movedDeparture!.CountryType));

        var backArrival = await new UpdateSeasonalFlightScheduleArrivalFlightCommandHandler(context, resolver).HandleAsync(
            new UpdateSeasonalFlightScheduleArrivalFlightCommand(arrival.Id, ScheduleArrival("JFK", "AYT")), Ct);
        Assert.Equal("I", backArrival!.CountryType);
        Assert.Throws<ArgumentException>(() => context.Set<SeasonalFlightScheduleArrivalFlight>().First().UpdateCountryType(""));
    }

    private static UpdateArrivalFlightRequest Arrival(string origin, string previous) =>
        new(_noon, origin, "J", "100", "SKD", PreviousAirportCode: previous);

    private static UpdateDepartureFlightRequest Departure(string destination, string next) =>
        new(_noon, destination, "J", "101", "SKD", NextAirportCode: next);

    private static SeasonalFlightScheduleArrivalFlightRequest ScheduleArrival(string origin, string? previous) =>
        new("W26", "TK", "100", null, null, null, "1234567", 1, false, null, false, null, _noon, _noon, _noon.AddDays(30), origin, previous);

    private static SeasonalFlightScheduleDepartureFlightRequest ScheduleDeparture(string destination, string? next) =>
        new("W26", "TK", "101", null, null, null, "1234567", 1, false, null, false, null, _noon, null, _noon, _noon.AddDays(30), destination, next);
}
