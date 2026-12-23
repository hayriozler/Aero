using System.Text.Json;
using Aero.Scanner.DataExchange.AeroFlightSource;
using Aero.Scanner.Application;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Scanner.Tests;

public class AeroFlightSourceTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private const string _arrival = """
        {"flightType":"Arrival","tenantTimeZone":"Europe/Istanbul",
         "flight":{"id":42,"airlineCode":"TK","flightNumber":"1234","status":"LND","countryType":"I","sta":"2026-12-06T10:00:00+00:00","eta":"2026-12-06T10:20:00+00:00",
                   "originAirportCode":"LHR","terminalCode":"T1","aircraftCode":"TC-ABC"},
         "beltsResources":[{"operation":"unchanged","resource":{"code":"B1"}},{"operation":"deleted","resource":{"code":"B2"}},{"operation":"inserted","resource":{"code":"B3"}}]}
        """;

    [Fact]
    public void An_arrival_update_becomes_a_flight_with_its_belts_without_the_deleted_one()
    {
        var flight = AeroFlightMessageMapper.Map(Parse(_arrival));

        Assert.NotNull(flight);
        Assert.Equal("Arrival", flight.Direction);
        Assert.Equal("42", flight.RemoteId);
        Assert.Equal("LND", flight.StatusCode);
        Assert.Equal("LHR", flight.OtherAirport);
        Assert.Equal("TC-ABC", flight.Registration);
        Assert.Equal(new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc), flight.ScheduledUtc);
        Assert.Equal("B1,B3", flight.Belts);
        Assert.Equal("I", flight.CountryType);
    }

    [Fact]
    public void The_previous_and_next_airport_of_a_message_are_read()
    {
        var arrival = AeroFlightMessageMapper.Map(Parse("""
            {"flightType":"Arrival","flight":{"id":1,"airlineCode":"TK","flightNumber":"8","sta":"2026-12-06T10:00:00+00:00","originAirportCode":"JFK","previousAirportCode":"LHR"}}
            """));
        var departure = AeroFlightMessageMapper.Map(Parse("""
            {"flightType":"Departure","flight":{"id":2,"airlineCode":"TK","flightNumber":"9","std":"2026-12-06T10:00:00+00:00","destinationAirportCode":"JFK","nextAirportCode":"AMS"}}
            """));

        Assert.Equal(("JFK", "LHR"), (arrival!.OtherAirport, arrival.StopAirport));
        Assert.Equal(("JFK", "AMS"), (departure!.OtherAirport, departure.StopAirport));
    }

    [Fact]
    public void A_message_without_a_belt_list_leaves_the_belts_unchanged()
    {
        var flight = AeroFlightMessageMapper.Map(Parse("""
            {"flightType":"Departure","flight":{"id":7,"airlineCode":"TK","flightNumber":"9","std":"2026-12-06T10:00:00+00:00","destinationAirportCode":"AMS"}}
            """));

        Assert.NotNull(flight);
        Assert.Null(flight.Belts);
        Assert.Null(flight.CountryType);
    }

    [Fact]
    public void A_message_without_the_data_a_flight_needs_is_skipped()
    {
        Assert.Null(AeroFlightMessageMapper.Map(Parse("""{"flightType":"Arrival","flight":{"id":1}}""")));
        Assert.Null(AeroFlightMessageMapper.Map(Parse("""{"flight":{"id":1}}""")));
    }

    [Fact]
    public void A_deleted_message_gives_the_direction_and_id()
    {
        var deleted = AeroFlightMessageMapper.MapDeleted(Parse("""{"flightType":"Departure","flight":{"id":99}}"""));

        Assert.Equal(("Departure", "99"), deleted);
    }

    [Fact]
    public void Aero_Flight_is_used_only_by_a_tenant_with_the_FLIGHT_interface()
    {
        TenantInfo Tenant(params string[] interfaces) =>
            new("AYT", "AYT AIRPORT", "AYT", true, [.. interfaces.Select(i => new TenantInterfaceInfo(i, []))]);

        Assert.True(AeroFlightSourceOptions.IsEnabledFor(Tenant("SCANNER", "FLIGHT")));
        Assert.False(AeroFlightSourceOptions.IsEnabledFor(Tenant("SCANNER")));
    }

    [Fact]
    public void Flight_status_targets_depend_on_the_direction()
    {
        Assert.True(FlightStatusNames.IsValid("Departure", "Boarding"));
        Assert.False(FlightStatusNames.IsValid("Arrival", "Boarding"));
        Assert.True(FlightStatusNames.IsValid("Arrival", "Landed"));
        Assert.False(FlightStatusNames.IsValid("Other", "Landed"));
    }
}
