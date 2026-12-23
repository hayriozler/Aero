using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.Validators;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

/// <summary>The airline of a flight can be changed on an edit; the number, the link and the number-per-day rule stay.</summary>
public class FlightAirlineChangeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset _sta = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static async Task<(AeroFlightDbContext Db, ArrivalFlight Arrival, DepartureFlight Departure)> ArrangeAsync()
    {
        var db = await FlightServices.ContextAsync(Guid.NewGuid().ToString());
        db.AddRange(Airline.Create("TK", "TK"), Airline.Create("PC", "PC"));
        var arrival = ArrivalFlight.Create("TK", "TK 100", _sta, "LHR", "I");
        arrival.SetFlightDate(new DateOnly(2026, 12, 16));
        var departure = DepartureFlight.Create("TK", "TK 101", _sta.AddHours(2), "LHR", "I");
        departure.SetFlightDate(new DateOnly(2026, 12, 16));
        db.AddRange(arrival, departure);
        await db.SaveChangesAsync(Ct);
        arrival.LinkDepartureFlight(departure.Id);
        departure.LinkArrivalFlight(arrival.Id);
        await db.SaveChangesAsync(Ct);
        return (db, arrival, departure);
    }

    private static UpdateArrivalFlightRequest Edit(string? airline) =>
        new(_sta, "LHR", "J", "TK 100", "SKD") { AirlineCode = airline };

    [Fact]
    public async Task The_new_airline_is_stored_and_nothing_else_about_the_flight_identity_changes()
    {
        var (db, arrival, departure) = await ArrangeAsync();
        await using var _ = db;

        var result = await FlightServices.Update(db).ReplaceArrivalAsync(arrival.Id, Edit("PC"), Ct);

        Assert.Equal(UpdateFlightOutcome.Updated, result.Outcome);
        db.ChangeTracker.Clear();
        var stored = await db.Query<ArrivalFlight>().SingleAsync(f => f.Id == arrival.Id, Ct);
        Assert.Equal(("PC", "TK 100", departure.Id), (stored.AirlineCode, stored.FlightNumber, stored.DepartureFlightId!.Value));
        Assert.Equal("TK", (await db.Query<DepartureFlight>().SingleAsync(f => f.Id == departure.Id, Ct)).AirlineCode);
    }

    [Fact]
    public async Task A_departure_airline_is_stored_too()
    {
        var (db, _, departure) = await ArrangeAsync();
        await using var __ = db;

        var request = new UpdateDepartureFlightRequest(_sta.AddHours(2), "LHR", "J", "TK 101", "SKD") { AirlineCode = "PC" };
        var result = await FlightServices.Update(db).ReplaceDepartureAsync(departure.Id, request, Ct);

        Assert.Equal(UpdateFlightOutcome.Updated, result.Outcome);
        db.ChangeTracker.Clear();
        Assert.Equal("PC", (await db.Query<DepartureFlight>().SingleAsync(f => f.Id == departure.Id, Ct)).AirlineCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("TK")]
    public async Task No_airline_or_the_same_one_keeps_it(string? airline)
    {
        var (db, arrival, _) = await ArrangeAsync();
        await using var __ = db;

        var result = await FlightServices.Update(db).ReplaceArrivalAsync(arrival.Id, Edit(airline), Ct);

        Assert.Equal(UpdateFlightOutcome.Updated, result.Outcome);
        Assert.Equal("TK", arrival.AirlineCode);
    }

    [Fact]
    public async Task An_airline_that_is_not_in_the_list_is_refused_and_nothing_is_saved()
    {
        var (db, arrival, _) = await ArrangeAsync();
        await using var __ = db;

        var result = await FlightServices.Update(db).ReplaceArrivalAsync(arrival.Id, Edit("ZZ"), Ct);

        Assert.Equal(UpdateFlightOutcome.UnknownAirline, result.Outcome);
        Assert.Equal("TK", arrival.AirlineCode);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("ABCD", false)]
    [InlineData("PC", true)]
    [InlineData(null, true)]
    public void The_airline_of_an_edit_is_a_code_of_up_to_three_characters(string? airline, bool valid) =>
        Assert.Equal(valid, new UpdateArrivalFlightRequestValidator().Validate(Edit(airline)).IsValid);
}
