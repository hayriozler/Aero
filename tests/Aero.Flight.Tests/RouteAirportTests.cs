using Aero.Flight.Domain.Ops;

namespace Aero.Flight.Tests;

public class RouteAirportTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_direct_flight_has_the_same_code_as_stop_and_end()
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, "LHR", "D");
        var departure = DepartureFlight.Create("TK", "101", _time, "JFK", "D", " ");

        Assert.Equal("LHR", arrival.PreviousAirportCode);
        Assert.Equal("JFK", departure.NextAirportCode);
    }

    [Fact]
    public void The_stop_of_a_direct_flight_follows_a_new_origin_or_destination()
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, "LHR", "D");
        var departure = DepartureFlight.Create("TK", "101", _time, "JFK", "D");

        arrival.UpdateOrigin("CDG");
        departure.UpdateDestination("EWR");

        Assert.Equal(("CDG", "CDG"), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
        Assert.Equal(("EWR", "EWR"), (departure.DestinationAirportCode, departure.NextAirportCode));
    }

    [Fact]
    public void A_stop_that_is_given_is_kept_when_the_origin_or_destination_changes()
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, "JFK", "D", "LHR");
        var departure = DepartureFlight.Create("TK", "101", _time, "JFK", "D", "LHR");

        arrival.UpdateOrigin("EWR", previousAirportCode: "LHR");
        departure.UpdateDestination("EWR", "LHR");

        Assert.Equal(("EWR", "LHR"), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
        Assert.Equal(("EWR", "LHR"), (departure.DestinationAirportCode, departure.NextAirportCode));
    }

    [Theory]
    [InlineData("LHR", null, "LHR", "LHR")]
    [InlineData("LHR", " ", "LHR", "LHR")]
    [InlineData(null, "CDG", "CDG", "CDG")]
    [InlineData("", "CDG", "CDG", "CDG")]
    [InlineData("LHR", "CDG", "LHR", "CDG")]
    public void A_missing_route_airport_takes_the_value_of_the_other_one(string? first, string? second, string expectedFirst, string expectedSecond)
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, first, "D", second);
        var departure = DepartureFlight.Create("TK", "101", _time, first, "D", second);

        Assert.Equal((expectedFirst, expectedSecond), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
        Assert.Equal((expectedFirst, expectedSecond), (departure.DestinationAirportCode, departure.NextAirportCode));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", " ")]
    public void A_flight_with_neither_route_airport_is_refused(string? first, string? second)
    {
        var arrival = Assert.Throws<MissingRouteAirportException>(() => ArrivalFlight.Create("TK", "100", _time, first, "D", second));
        var departure = Assert.Throws<MissingRouteAirportException>(() => DepartureFlight.Create("TK", "101", _time, first, "D", second));

        Assert.Contains("origin or its previous airport", arrival.Message);
        Assert.Contains("final destination or its next airport", departure.Message);
    }

    [Fact]
    public void An_edit_that_clears_both_airports_is_refused_and_leaves_the_flight_unchanged()
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, "LHR", "D", "CDG");
        var departure = DepartureFlight.Create("TK", "101", _time, "LHR", "D", "CDG");

        Assert.Throws<MissingRouteAirportException>(() => arrival.UpdateOrigin(null));
        Assert.Throws<MissingRouteAirportException>(() => departure.UpdateDestination(" "));

        Assert.Equal(("LHR", "CDG"), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
        Assert.Equal(("LHR", "CDG"), (departure.DestinationAirportCode, departure.NextAirportCode));
    }

    [Fact]
    public void A_missing_airport_is_filled_when_an_edit_gives_only_one()
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, "LHR", "D", "CDG");

        arrival.UpdateOrigin(null, previousAirportCode: "FRA");

        Assert.Equal(("FRA", "FRA"), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
    }

    [Fact]
    public void Naming_the_end_as_the_stop_makes_the_flight_direct()
    {
        var departure = DepartureFlight.Create("TK", "101", _time, "JFK", "D", "LHR");

        departure.UpdateDestination("JFK", "JFK");

        Assert.Equal("JFK", departure.NextAirportCode);
    }
}
