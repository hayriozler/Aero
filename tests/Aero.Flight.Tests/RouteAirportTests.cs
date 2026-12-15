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
    public void A_stop_is_kept_when_only_the_origin_or_destination_changes()
    {
        var arrival = ArrivalFlight.Create("TK", "100", _time, "JFK", "D", "LHR");
        var departure = DepartureFlight.Create("TK", "101", _time, "JFK", "D", "LHR");

        arrival.UpdateOrigin("EWR");
        departure.UpdateDestination("EWR");

        Assert.Equal(("EWR", "LHR"), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
        Assert.Equal(("EWR", "LHR"), (departure.DestinationAirportCode, departure.NextAirportCode));
    }

    [Fact]
    public void Naming_the_end_as_the_stop_makes_the_flight_direct()
    {
        var departure = DepartureFlight.Create("TK", "101", _time, "JFK", "D", "LHR");

        departure.UpdateDestination("JFK", "JFK");

        Assert.Equal("JFK", departure.NextAirportCode);
    }
}
