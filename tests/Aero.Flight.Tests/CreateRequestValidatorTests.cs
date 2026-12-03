using Aero.Flight.Application.OpsFlights.Validators;
using Aero.Flight.Contracts.Requests.Flights;

namespace Aero.Flight.Tests;

public class CreateRequestValidatorTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_arrival_can_be_created_without_a_flight_type()
    {
        var result = new ArrivalCreateRequestValidator().Validate(new ArrivalCreateRequest("TK", "TK100", _time, "LHR"));

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
    }

    [Fact]
    public void A_departure_can_be_created_without_a_flight_type()
    {
        var result = new DepartureCreateRequestValidator().Validate(new DepartureCreateRequest("TK", "TK101", _time, "LHR"));

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
    }

    [Fact]
    public void A_flight_type_is_still_accepted()
    {
        var arrival = new ArrivalCreateRequestValidator().Validate(new ArrivalCreateRequest("TK", "TK100", _time, "LHR", "C"));
        var departure = new DepartureCreateRequestValidator().Validate(new DepartureCreateRequest("TK", "TK101", _time, "LHR", "C"));

        Assert.True(arrival.IsValid);
        Assert.True(departure.IsValid);
    }

    [Fact]
    public void A_flight_type_that_is_too_long_is_still_rejected()
    {
        var result = new ArrivalCreateRequestValidator().Validate(
            new ArrivalCreateRequest("TK", "TK100", _time, "LHR", new string('X', 11)));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(ArrivalCreateRequest.FlightTypeCode));
    }
}
