using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Requests.Flights;
using static Aero.Flight.Tests.FlightServices;

namespace Aero.Flight.Tests;

public class FlightCountryTypeTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_arrival_takes_its_country_type_from_origin_and_previous_on_create_and_edit()
    {
        await using var context = await ContextAsync(nameof(An_arrival_takes_its_country_type_from_origin_and_previous_on_create_and_edit));
        var (_, flight) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "LHR"), Ct);
        Assert.Equal("I", flight!.CountryType);

        // The edit screen sends the origin as the previous airport of a direct flight.
        await Update(context).ReplaceArrivalAsync(flight.Id, new UpdateArrivalFlightRequest(_noon, "ZMA", "J", "100", "SKD", PreviousAirportCode: "ZMA"), Ct);
        Assert.Equal("D", flight.CountryType);

        await Update(context).ReplaceArrivalAsync(flight.Id, new UpdateArrivalFlightRequest(_noon, "ZMA", "J", "100", "SKD", PreviousAirportCode: "JFK"), Ct);
        Assert.Equal("I", flight.CountryType);
    }

    [Fact]
    public async Task A_departure_takes_its_country_type_from_final_destination_and_next_on_create_and_edit()
    {
        await using var context = await ContextAsync(nameof(A_departure_takes_its_country_type_from_final_destination_and_next_on_create_and_edit));
        var (_, flight) = await Creation(context).CreateDepartureAsync(new DepartureFlightCreationInput("TK", "101", _noon, "ZMA"), Ct);
        Assert.Equal("D", flight!.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, new UpdateDepartureFlightRequest(_noon, "LHR", "J", "101", "SKD"), Ct);
        Assert.Equal("I", flight.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, new UpdateDepartureFlightRequest(_noon, "ZMA", "J", "101", "SKD", NextAirportCode: "ZMA"), Ct);
        Assert.Equal("D", flight.CountryType);
    }
}
