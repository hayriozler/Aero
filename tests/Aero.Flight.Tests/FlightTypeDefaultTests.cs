using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;

namespace Aero.Flight.Tests;

public class FlightTypeDefaultTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_default_type_is_scheduled_passenger()
    {
        Assert.Equal("J", FlightTypeCodes.ScheduledPassenger);
    }

    [Fact]
    public void A_new_arrival_without_a_type_is_a_scheduled_passenger_flight()
    {
        var flight = ArrivalFlight.Create("TK", "TK100", _time, "LHR", "D");

        Assert.Equal(FlightTypeCodes.ScheduledPassenger, flight.FlightTypeCode);
    }

    [Fact]
    public void A_new_departure_without_a_type_is_a_scheduled_passenger_flight()
    {
        var flight = DepartureFlight.Create("TK", "TK101", _time, "LHR", "D");

        Assert.Equal(FlightTypeCodes.ScheduledPassenger, flight.FlightTypeCode);
    }

    [Fact]
    public void A_type_given_by_the_requester_replaces_the_default()
    {
        var flight = DepartureFlight.Create("TK", "TK101", _time, "LHR", "D");

        flight.UpdateFlightTypeCode("C");

        Assert.Equal("C", flight.FlightTypeCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_type_keeps_the_current_one(string? blank)
    {
        var flight = ArrivalFlight.Create("TK", "TK100", _time, "LHR", "D");

        flight.UpdateFlightTypeCode(blank);
        Assert.Equal(FlightTypeCodes.ScheduledPassenger, flight.FlightTypeCode);

        flight.UpdateFlightTypeCode("F");
        flight.UpdateFlightTypeCode(blank);
        Assert.Equal("F", flight.FlightTypeCode);
    }

    [Fact]
    public void The_type_is_trimmed()
    {
        var flight = ArrivalFlight.Create("TK", "TK100", _time, "LHR", "D");

        flight.UpdateFlightTypeCode(" G ");

        Assert.Equal("G", flight.FlightTypeCode);
    }
}
