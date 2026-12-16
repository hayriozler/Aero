using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Domain;

namespace Aero.Flight.Tests;

/// <summary>One flight per flight number, direction and scheduled day at the station, whatever the airline code.</summary>
public class FlightDayTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The reported pair: 16.12 02:15 and 16.12 20:50 in Istanbul are two UTC days, 15.12 and 16.12.
    private static readonly DateTimeOffset _early = new(2026, 12, 15, 23, 15, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _late = new(2026, 12, 16, 17, 50, 0, TimeSpan.Zero);

    private static async Task<AeroFlightDbContext> IstanbulAsync()
    {
        var db = await FlightServices.ContextAsync(Guid.NewGuid().ToString());
        db.Add(AeroConfiguration.Create(FlightDay.TimeZoneConfigName, "Europe/Istanbul", "string"));
        await db.SaveChangesAsync(Ct);
        return db;
    }

    private static ArrivalFlightCreationInput Arrival(string number, DateTimeOffset sta) => new("TK", number, sta, "LHR");

    private static DepartureFlightCreationInput Departure(string number, DateTimeOffset std) => new("TK", number, std, "LHR");

    private static UpdateArrivalFlightRequest Edit(string number, DateTimeOffset sta, string status = "SCH") =>
        new(sta, "LHR", "J", number, status, null, null, null, null, null, null, null, null, null);

    [Fact]
    public async Task The_flight_date_is_the_day_at_the_station()
    {
        await using var db = await IstanbulAsync();

        var (_, arrival) = await FlightServices.Creation(db).CreateArrivalAsync(Arrival("TK 100", _early), Ct);
        var (_, departure) = await FlightServices.Creation(db).CreateDepartureAsync(Departure("TK 100", _early), Ct);

        Assert.Equal(new DateOnly(2026, 12, 16), arrival!.FlightDate);
        Assert.Equal(new DateOnly(2026, 12, 16), departure!.FlightDate);
    }

    [Fact]
    public async Task A_second_flight_on_the_same_station_day_is_refused_per_direction()
    {
        await using var db = await IstanbulAsync();
        var creation = FlightServices.Creation(db);
        await creation.CreateArrivalAsync(Arrival("TK 100", _early), Ct);

        var (second, _) = await creation.CreateArrivalAsync(Arrival("tk100", _late), Ct);
        var (departure, _) = await creation.CreateDepartureAsync(Departure("TK 100", _late), Ct);
        var (secondDeparture, _) = await creation.CreateDepartureAsync(Departure("TK 100", _early), Ct);
        var (nextDay, _) = await creation.CreateArrivalAsync(Arrival("TK 100", _late.AddDays(1)), Ct);

        Assert.Equal(CreateFlightOutcome.DuplicateFlight, second);
        Assert.Equal(CreateFlightOutcome.Created, departure);
        Assert.Equal(CreateFlightOutcome.DuplicateFlight, secondDeparture);
        Assert.Equal(CreateFlightOutcome.Created, nextDay);
    }

    [Fact]
    public async Task A_cancelled_flight_still_holds_its_number()
    {
        await using var db = await IstanbulAsync();
        var creation = FlightServices.Creation(db);
        var (_, flight) = await creation.CreateArrivalAsync(Arrival("TK 100", _early), Ct);
        flight!.Cancel(_early);
        await db.SaveChangesAsync(Ct);

        var (outcome, _) = await creation.CreateArrivalAsync(Arrival("TK 100", _late), Ct);

        Assert.Equal(CreateFlightOutcome.DuplicateFlight, outcome);
    }

    [Fact]
    public async Task An_edit_cannot_take_the_number_and_day_of_another_flight()
    {
        await using var db = await IstanbulAsync();
        var creation = FlightServices.Creation(db);
        var update = FlightServices.Update(db);
        await creation.CreateArrivalAsync(Arrival("TK 100", _early), Ct);
        var (_, otherNumber) = await creation.CreateArrivalAsync(Arrival("TK 101", _late), Ct);
        var (_, otherDay) = await creation.CreateArrivalAsync(Arrival("TK 100", _late.AddDays(1)), Ct);

        var renumbered = await update.ReplaceArrivalAsync(otherNumber!.Id, Edit("TK 100", _late), Ct);
        var moved = await update.ReplaceArrivalAsync(otherDay!.Id, Edit("TK 100", _late), Ct);
        var sameDay = await update.ReplaceArrivalAsync(otherDay.Id, Edit("TK 100", _late.AddDays(1).AddHours(1)), Ct);
        var lateEvening = await update.ReplaceArrivalAsync(otherDay.Id, Edit("TK 100", _late.AddDays(1).AddHours(4)), Ct);

        Assert.Equal(UpdateFlightOutcome.DuplicateFlight, renumbered.Outcome);
        Assert.Equal(UpdateFlightOutcome.DuplicateFlight, moved.Outcome);
        Assert.Equal(UpdateFlightOutcome.Updated, sameDay.Outcome);
        // 21:50 UTC on the 17th is the 18th in Istanbul.
        Assert.Equal(UpdateFlightOutcome.Updated, lateEvening.Outcome);
        Assert.Equal(new DateOnly(2026, 12, 18), otherDay.FlightDate);
    }

    [Fact]
    public async Task The_airline_code_does_not_make_it_another_flight()
    {
        await using var db = await IstanbulAsync();
        var creation = FlightServices.Creation(db);
        await creation.CreateArrivalAsync(new("AYM", "AYM 1000", _early, "LHR"), Ct);

        var (outcome, _) = await creation.CreateArrivalAsync(new("9Y", "aym1000", _late, "LHR"), Ct);

        Assert.Equal(CreateFlightOutcome.DuplicateFlight, outcome);
    }

    [Fact]
    public async Task Estimated_and_actual_times_do_not_change_the_flight_date_or_count()
    {
        await using var db = await IstanbulAsync();
        var creation = FlightServices.Creation(db);
        var (_, flight) = await creation.CreateArrivalAsync(Arrival("TK 100", _early), Ct);
        var nextDay = _early.AddDays(1);

        var edited = await FlightServices.Update(db).ReplaceArrivalAsync(flight!.Id,
            Edit("TK 100", _early) with { Eta = nextDay, Ata = nextDay, OnBlock = nextDay }, Ct);
        var (another, _) = await creation.CreateArrivalAsync(Arrival("TK 100", nextDay), Ct);

        Assert.Equal(UpdateFlightOutcome.Updated, edited.Outcome);
        Assert.Equal(new DateOnly(2026, 12, 16), flight.FlightDate);
        Assert.Equal(CreateFlightOutcome.Created, another);
    }
}
