using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>The events of the parser applied to the real Scanner schema (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class ParsedMessageApplierTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static readonly DateTime _t0 = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
    private const string _tag = "0220123456";

    private static ParsedMessageApplier Applier(Aero.Scanner.Infrastructure.AeroScanDataContext db) => ScannerPostgresFixture.Applier(db);

    private static async Task SeedFlightAsync(string cs, string number = "400")
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.DepartureFlightSet.Add(DepartureFlight.Create("R" + number, "LH", number, "JFK", "JFK", _t0.AddHours(6), DateOnly.FromDateTime(_t0), null));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static ParsedMessageResponse Bag(string type, long id, long textId, string seat = "12A", string number = "400", string[]? tags = null,
        ParsedPassengerResponse? passenger = null, string destination = "JFK") =>
        new(id, textId, type, null, 'L', "FRA", "LH", number, "12NOV", destination, true, true, null, [.. tags ?? [_tag]], [],
            type is "BSM" or "BSMCHG" ? passenger ?? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, seat) : null,
            null, _t0);

    private static FlightEventResponse Flight(string type, long id, DateTime at, string number = "400") =>
        new(id, id, type, at, null, 'L', "LH", number, "12NOV", "FRA", "JFK", "JFK", "JFK", ["JFK"], at);

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ParsedMessageResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await Applier(db).ApplyBagEventAsync(e, TestContext.Current.CancellationToken);
    }

    private static async Task<ApplyOutcome> ApplyAsync(string cs, FlightEventResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await Applier(db).ApplyFlightEventAsync(e, TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "The migration adds the baggage state columns to the departure flights")]
    public async Task Migration_has_the_baggage_state_columns()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedFlightAsync(cs);
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var flight = await db.DepartureFlightSet.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(flight.BaggageState);
    }

    [Fact(DisplayName = "FOM and FCM set the baggage state of the departure flight; applying one again changes nothing; an older one is ignored")]
    public async Task Flight_events_set_the_state_in_order()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedFlightAsync(cs);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Flight("FOM", 1, _t0)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Flight("FCM", 2, _t0.AddHours(1))));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Flight("FCM", 2, _t0.AddHours(1))));
        await ApplyAsync(cs, Flight("FOM", 1, _t0)); // delivered again, late

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var flight = await db.DepartureFlightSet.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("CLOSED", flight.BaggageState);
        Assert.Equal(_t0.AddHours(1), flight.BaggageStateAtUtc);
    }

    [Fact(DisplayName = "With several BRS flights of the same number and date, a flight event goes to the one that flies to one of its destinations")]
    public async Task Flight_event_is_matched_by_destination()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var seed = ScannerPostgresFixture.CreateContext(cs))
        {
            seed.DepartureFlightSet.Add(DepartureFlight.Create("R1", "LH", "400", "JFK", "JFK", _t0.AddHours(6), DateOnly.FromDateTime(_t0), null));
            seed.DepartureFlightSet.Add(DepartureFlight.Create("R2", "LH", "400", "MUC", "MUC", _t0.AddHours(6), DateOnly.FromDateTime(_t0), null));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var e = new FlightEventResponse(1, 1, "FOM", _t0, null, 'L', "LH", "400", "12NOV", "FRA", "EWR", "EWR", "JFK", ["EWR", "JFK"], _t0);
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, e));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var flights = await db.DepartureFlightSet.ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal("OPEN", flights.Single(f => f.DestinationAirport == "JFK").BaggageState);
            Assert.NotEqual("OPEN", flights.Single(f => f.DestinationAirport == "MUC").BaggageState);
        }

        var none = e with { Id = 2, Destination = "LHR", NextDestination = "LHR", FinalDestination = "LHR", Destinations = ["LHR"] };
        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, none));
    }

    [Fact(DisplayName = "A flight event for a flight the Scanner does not have is deferred; DBM and unknown flights data are skipped")]
    public async Task Unknown_flight_is_deferred()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Flight("FOM", 1, _t0)));
        Assert.Equal(ApplyOutcome.Skipped, await ApplyAsync(cs, Flight("DBM", 2, _t0)));
        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Bag("BSM", 3, 3)));
    }

    [Fact(DisplayName = "BSM creates the passenger and the bag once; the same event again and a BSM CHG update them instead of adding rows")]
    public async Task Bsm_is_an_idempotent_upsert()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedFlightAsync(cs);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, 10)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, 10)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSMCHG", 2, 11, seat: "14C", destination: "LHR")));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var bag = await db.DepartureBagSet.Include(b => b.FlightPassenger).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(_tag, bag.TagNumber);
        Assert.Equal("LHR", bag.Destination);
        Assert.Equal("14C", bag.FlightPassenger.Seat);
        Assert.Equal("DOE/JOHN", bag.FlightPassenger.PassengerName);
        Assert.Equal(DepartureBaggageStatus.Waiting, bag.DepartureBaggageStatus);
        Assert.Equal(1, await db.DepartureFlightPassengerSet.CountAsync(TestContext.Current.CancellationToken));
        var history = await db.BagTrackingEventSet.OrderBy(h => h.Id).Select(h => new { h.TextMessageId, h.EventType }).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([TrackingEventType.BsmReceived, TrackingEventType.BsmChanged], history.Select(h => h.EventType));
        Assert.Equal([10L, 11L], history.Select(h => h.TextMessageId ?? 0));
    }

    [Fact(DisplayName = "BSM DEL deletes the bag, a newer BSM brings it back, BUM unloads it; the operational status of a loaded bag survives a BSM CHG")]
    public async Task Del_bum_and_reactivation()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedFlightAsync(cs);
        await ApplyAsync(cs, Bag("BSM", 1, 10));

        await ApplyAsync(cs, Bag("BSMDEL", 2, 11));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var deleted = await db.DepartureBagSet.SingleAsync(TestContext.Current.CancellationToken);
            Assert.True(deleted.IsDeleted);
            Assert.Equal(DepartureBaggageStatus.Deleted, deleted.DepartureBaggageStatus);
        }

        await ApplyAsync(cs, Bag("BSM", 3, 12));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var bag = await db.DepartureBagSet.SingleAsync(TestContext.Current.CancellationToken);
            Assert.False(bag.IsDeleted);
            Assert.Equal(DepartureBaggageStatus.Waiting, bag.DepartureBaggageStatus);
            bag.Load(null, null);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ApplyAsync(cs, Bag("BSMCHG", 4, 13, seat: "15D"));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
            Assert.Equal(DepartureBaggageStatus.Loaded, (await db.DepartureBagSet.SingleAsync(TestContext.Current.CancellationToken)).DepartureBaggageStatus);

        await ApplyAsync(cs, Bag("BUM", 5, 14));
        await ApplyAsync(cs, Bag("BUM", 5, 14));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            Assert.Equal(DepartureBaggageStatus.UnLoaded, (await db.DepartureBagSet.SingleAsync(TestContext.Current.CancellationToken)).DepartureBaggageStatus);
            Assert.Equal(1, await db.BagTrackingEventSet.CountAsync(h => h.EventType == TrackingEventType.UnloadRequested, TestContext.Current.CancellationToken));
        }
    }

    [Fact(DisplayName = "A DEL or BUM for a bag the Scanner does not have yet is deferred; a BPM is recorded without a bag; BCM is skipped; a BSM without passenger is skipped")]
    public async Task Deferred_and_skipped_events()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedFlightAsync(cs);

        Assert.Equal(ApplyOutcome.DeferredForBag, await ApplyAsync(cs, Bag("BSMDEL", 1, 10)));
        Assert.Equal(ApplyOutcome.DeferredForBag, await ApplyAsync(cs, Bag("BUM", 2, 11)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BPM", 3, 12)));
        Assert.Equal(ApplyOutcome.Skipped, await ApplyAsync(cs, Bag("BCMFOM", 4, 13, tags: [])));
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var noPassenger = Bag("BSM", 5, 14) with { Passenger = null };
        Assert.Equal(ApplyOutcome.Skipped, await Applier(db).ApplyBagEventAsync(noPassenger, TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.DepartureBagSet.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Several bags of one BSM share one passenger; the airline class map and the passenger numbers are used")]
    public async Task Several_bags_one_passenger()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedFlightAsync(cs);
        await ApplyAsync(cs, Bag("BSM", 1, 10, tags: [_tag, "0220123457"]));
        // The same passenger again, found by the security number although the name is written differently.
        await ApplyAsync(cs, Bag("BSM", 2, 11, tags: ["0220123458"], passenger: new ParsedPassengerResponse('C', "DOE/J", "001", "123", 'J', null, "12A")));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(1, await db.DepartureFlightPassengerSet.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(3, await db.DepartureBagSet.CountAsync(TestContext.Current.CancellationToken));
        var classes = await db.DepartureBagSet.OrderBy(b => b.TagNumber).Select(b => b.Class).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([BaggageClass.Economy, BaggageClass.Economy, BaggageClass.Business], classes);
    }
}
