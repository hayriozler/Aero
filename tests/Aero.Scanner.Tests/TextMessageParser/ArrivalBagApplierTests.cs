using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Application.TextMessages.Handlers;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>The arrival bag events of the parser applied to the real Scanner schema (PostgreSQL, Docker), and the handler set.</summary>
[Trait("Kind", "Postgres")]
public class ArrivalBagApplierTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static readonly DateTime _t0 = new(2026, 11, 11, 8, 0, 0, DateTimeKind.Utc);
    private const string _tag = "0220123456";

    private static ParsedMessageApplier Applier(Aero.Scanner.Infrastructure.AeroScanDataContext db) => ScannerPostgresFixture.Applier(db);

    private static async Task SeedArrivalFlightAsync(string cs, string number = "100", string origin = "JFK")
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.ArrivalFlightSet.Add(ArrivalFlight.Create("A" + number + origin, "LH", number, origin, origin, _t0.AddHours(6), DateOnly.FromDateTime(_t0), null));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static ArrivalBaggageEventResponse Bag(string type, long id, long textId, string seat = "12A", string number = "100", string tag = _tag,
        string origin = "JFK", ParsedPassengerResponse? passenger = null) =>
        new(id, textId, type, _t0, null, 'X', "FRA", "LH", number, "11NOV", origin, 'Y', tag, null,
            [new ParsedInboundFlightResponse("LH", number, "11NOV", origin, 'Y')],
            type is "BSM" or "BSMCHG" ? passenger ?? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, seat) : null, null, _t0);

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ArrivalBaggageEventResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await Applier(db).ApplyArrivalBagEventAsync(e, TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "Arrival BSM creates the passenger and the bag on the existing arrival flight once; the same event again and a BSM CHG update them")]
    public async Task Bsm_is_an_idempotent_upsert()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedArrivalFlightAsync(cs);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, 10)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, 10)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSMCHG", 2, 11, seat: "14C")));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var bag = await db.ArrivalBagSet.Include(b => b.FlightPassenger).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(_tag, bag.TagNumber);
        Assert.Equal('X', bag.SourceIndicator);
        Assert.Equal("FRA", bag.SourceAirportCode);
        Assert.Equal("14C", bag.FlightPassenger.Seat);
        Assert.Equal("DOE/JOHN", bag.FlightPassenger.PassengerName);
        Assert.Equal(ArrivalBaggageStatus.Waiting, bag.ArrivalBaggageStatus);
        Assert.Equal(1, await db.ArrivalFlightPassengerSet.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.ArrivalFlightSet.CountAsync(TestContext.Current.CancellationToken)); // no flight was created
        var history = await db.BagTrackingEventSet.OrderBy(h => h.Id).Select(h => new { h.TextMessageId, h.EventType }).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([TrackingEventType.BsmReceived, TrackingEventType.BsmChanged], history.Select(h => h.EventType));
        Assert.Equal([10L, 11L], history.Select(h => h.TextMessageId ?? 0));
        Assert.Equal(0, await db.DepartureBagSet.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Arrival BSM DEL marks the bag deleted (once in the history), a newer BSM brings it back; the operational status survives a CHG")]
    public async Task Del_and_reactivation()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedArrivalFlightAsync(cs);
        await ApplyAsync(cs, Bag("BSM", 1, 10));

        await ApplyAsync(cs, Bag("BSMDEL", 2, 11));
        await ApplyAsync(cs, Bag("BSMDEL", 2, 11));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            Assert.True((await db.ArrivalBagSet.SingleAsync(TestContext.Current.CancellationToken)).IsDeleted);
            Assert.Equal(1, await db.BagTrackingEventSet.CountAsync(h => h.EventType == TrackingEventType.BsmDeleted, TestContext.Current.CancellationToken));
        }

        await ApplyAsync(cs, Bag("BSM", 3, 12, seat: "16F"));
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var bag = await db.ArrivalBagSet.SingleAsync(TestContext.Current.CancellationToken);
            Assert.False(bag.IsDeleted);
            bag.Unload(null, "ops");
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ApplyAsync(cs, Bag("BSMCHG", 4, 13, seat: "17A"));
        await using var check = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(ArrivalBaggageStatus.Arrived, (await check.ArrivalBagSet.SingleAsync(TestContext.Current.CancellationToken)).ArrivalBaggageStatus);
    }

    [Fact(DisplayName = "An arrival event for a flight the BRS does not have is deferred and creates nothing; a DEL for an unknown bag is deferred; a BSM without passenger and a BPM are skipped")]
    public async Task Deferred_and_skipped()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Bag("BSM", 1, 10)));
        await SeedArrivalFlightAsync(cs);
        Assert.Equal(ApplyOutcome.DeferredForBag, await ApplyAsync(cs, Bag("BSMDEL", 2, 11)));
        Assert.Equal(ApplyOutcome.Skipped, await ApplyAsync(cs, Bag("BPM", 3, 12)));
        Assert.Equal(ApplyOutcome.Skipped, await ApplyAsync(cs, Bag("BSM", 4, 13) with { Passenger = null }));
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(0, await db.ArrivalBagSet.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.ArrivalFlightSet.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "With several arrival flights of the same number and date the one coming from the inbound origin is used")]
    public async Task Flight_is_chosen_by_origin()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedArrivalFlightAsync(cs, origin: "JFK");
        await SeedArrivalFlightAsync(cs, origin: "CDG");

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, 10, origin: "CDG")));
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var flight = await db.ArrivalBagSet.Select(b => b.FlightPassenger.Flight).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("CDG", flight.OriginAirport);
    }

    [Fact(DisplayName = "The handler set has one handler per message type of each feed; the unsupported ones say why and are skipped, an unknown type is skipped")]
    public async Task Handler_set_is_explicit()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var handlers = new ParserHandlers(new BrsOperations(db, ScannerPostgresFixture.Recorder(db), NullLogger.Instance));

        Assert.Equal(["BCMDBM", "BCMFCM", "BCMFOM", "BPM", "BSM", "BSMCHG", "BSMDEL", "BUM"], handlers.Bag.Keys.Order());
        Assert.Equal(["DBM", "FCM", "FOM"], handlers.Flight.Keys.Order());
        Assert.Equal(["BPM", "BSM", "BSMCHG", "BSMDEL"], handlers.ArrivalBag.Keys.Order());
        Assert.IsType<UnsupportedEventHandler<ParsedMessageResponse>>(handlers.Bag["BPM"]);
        Assert.IsType<UnsupportedEventHandler<ArrivalBaggageEventResponse>>(handlers.ArrivalBag["BPM"]);
        Assert.IsType<UnsupportedEventHandler<FlightEventResponse>>(handlers.Flight["DBM"]);
        Assert.IsType<FomHandler>(handlers.Flight["FOM"]);
        Assert.IsType<FcmHandler>(handlers.Flight["FCM"]);

        var unknown = Bag("BSM", 1, 1) with { MessageType = "XYZ" };
        Assert.Equal(ApplyOutcome.Skipped, await Applier(db).ApplyArrivalBagEventAsync(unknown, TestContext.Current.CancellationToken));
    }
}
