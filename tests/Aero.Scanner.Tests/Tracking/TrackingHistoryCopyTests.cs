extern alias MigrationsProject;

using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Tests.TextMessageParser;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TrackingHistoryCopy = MigrationsProject::Aero.Scanner.Migrations.TrackingHistoryCopy;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>Migration S3 and the copy of the old bag history into the tracking events (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class TrackingHistoryCopyTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _beforeTracking = "20261212190209_Inbox";
    private const string _tag = "0220123456";
    private const string _arrivalTag = "0220999999";
    private static readonly DateOnly _departureDay = new(2026, 11, 13);
    private static readonly DateOnly _arrivalDay = new(2026, 11, 14);
    private static readonly DateTime _eventTime = new(2026, 11, 12, 22, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Seeded(long DepartureBag, long ArrivalBag, int DepartureFlight, int ArrivalFlight);

    // One departure and one arrival bag, each on a flight with a handling company.
    private static async Task<Seeded> SeedBagsAsync(string cs, string departureNumber = "400")
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
        var departure = DepartureFlight.Create("D1", "TK", departureNumber, "JFK", "JFK", _eventTime, _departureDay, null);
        departure.SetHandlingCompany("CLB");
        var arrival = ArrivalFlight.Create("A1", "LH", "100", "FRA", "FRA", _eventTime, _arrivalDay, null);
        db.DepartureFlightSet.Add(departure);
        db.ArrivalFlightSet.Add(arrival);
        await db.SaveChangesAsync(Ct);

        var departing = DepartureFlightPassenger.Create(departure.Id, "DOE/JOHN", "001", "123", "JFK", false, "12A");
        var arriving = ArrivalFlightPassenger.Create(arrival.Id, "ROE/JANE", "002", "124", "AYT", false, "12B");
        db.DepartureFlightPassengerSet.Add(departing);
        db.ArrivalFlightPassengerSet.Add(arriving);
        await db.SaveChangesAsync(Ct);

        var departureBag = DepartureBag.Create(departing.Id, null, true, true, 'L', "AYT", _tag, "JFK", false, BaggageClass.Economy);
        var arrivalBag = ArrivalBag.Create(arriving.Id, 'X', "AYT", _arrivalTag, BaggageClass.Economy);
        db.DepartureBagSet.Add(departureBag);
        db.ArrivalBagSet.Add(arrivalBag);
        await db.SaveChangesAsync(Ct);
        return new(departureBag.Id, arrivalBag.Id, departure.Id, arrival.Id);
    }

    // The nth event is n minutes after the start, so that the order of the rows is known.
    private static async Task<long> OldDepartureEventAsync(string cs, long bagId, int minute, string eventId, long? messageId = null,
        int? deviceId = null, string? userName = null, string? description = null)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var bag = await db.DepartureBagSet.SingleAsync(b => b.Id == bagId, Ct);
        var row = DepartureBagEvent.Create(bag, messageId, eventId, deviceId, userName, description);
        db.DepartureBagEventSet.Add(row);
        db.Entry(row).Property(e => e.EventTime).CurrentValue = _eventTime.AddMinutes(minute);
        await db.SaveChangesAsync(Ct);
        return row.Id;
    }

    private static async Task<long> OldArrivalEventAsync(string cs, long bagId, int minute, string eventId, long? messageId = null,
        int? deviceId = null, string? userName = null, string? description = null)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var bag = await db.ArrivalBagSet.SingleAsync(b => b.Id == bagId, Ct);
        var row = ArrivalBagEvent.Create(bag, messageId, eventId, description, deviceId, userName);
        db.ArrivalBagEventSet.Add(row);
        db.Entry(row).Property(e => e.EventTime).CurrentValue = _eventTime.AddMinutes(minute);
        await db.SaveChangesAsync(Ct);
        return row.Id;
    }

    private static async Task<int> CopyAsync(string cs, int batchSize = 100_000)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new TrackingHistoryCopy(db).RunAsync("AYT", Ct, batchSize);
    }

    private static async Task<List<BagTrackingEvent>> EventsAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await db.BagTrackingEventSet.AsNoTracking().OrderBy(e => e.Direction).ThenBy(e => e.OccurredAtUtc).ToListAsync(Ct);
    }

    // The seeding writes these tables through the current model, which names them in the singular. Before the
    // SingularTableNames migration they are still plural, so they are renamed while the old rows are written.
    private static readonly (string Schema, string Table)[] _seeded =
    [
        ("references", "Company"), ("ops", "DepartureFlight"), ("ops", "ArrivalFlight"), ("ops", "DepartureFlightPassenger"),
        ("ops", "ArrivalFlightPassenger"), ("ops", "DepartureBag"), ("ops", "ArrivalBag"), ("ops", "DepartureBagEvent"), ("ops", "ArrivalBagEvent"),
    ];

    private static async Task RenameSeededTablesAsync(string cs, bool toSingular)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        foreach (var (schema, table) in _seeded)
        {
            var plural = table == "Company" ? "Companies" : table + "s";
            var (from, to) = toSingular ? (plural, table) : (table, plural);
            var sql = $"ALTER TABLE IF EXISTS \"{schema}\".\"{from}\" RENAME TO \"{to}\"";
            await db.Database.ExecuteSqlRawAsync(sql, Ct);
        }
    }

    private static async Task MigrateAsync(string cs, string? target)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        if (target is null)
        {
            // Still the database before S3 (no tracking table yet): give the seeded tables their old names back.
            var tracked = await db.Database.SqlQueryRaw<bool>(
                "SELECT to_regclass('ops.\"BagTrackingEvents\"') IS NOT NULL OR to_regclass('ops.\"BagTrackingEvent\"') IS NOT NULL AS \"Value\"").SingleAsync(Ct);
            if (!tracked) await RenameSeededTablesAsync(cs, toSingular: false);
        }
        await db.GetService<IMigrator>().MigrateAsync(target, Ct);
    }

    // A database as it is before S3, with data, and then S3 applied to it.
    private async Task<string> OldDatabaseAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await MigrateAsync(cs, _beforeTracking);
        await RenameSeededTablesAsync(cs, toSingular: true);
        return cs;
    }

    [Theory(DisplayName = "S3 and the copy: one row per old event id, with its type, source, key and flight")]
    [InlineData(100_000)]
    [InlineData(2)]
    public async Task One_row_per_old_id(int batchSize)
    {
        var cs = await OldDatabaseAsync();
        var seed = await SeedBagsAsync(cs);
        var load = await OldDepartureEventAsync(cs, seed.DepartureBag, 1, "LOAD", deviceId: 7, userName: "agent");
        var force = await OldDepartureEventAsync(cs, seed.DepartureBag, 2, "FORCE_LOAD", deviceId: 7, userName: "agent", description: "LATE");
        var unload = await OldDepartureEventAsync(cs, seed.DepartureBag, 3, "UNLOAD");
        await OldDepartureEventAsync(cs, seed.DepartureBag, 4, "BSM_RECEIVED", 11);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 5, "BSM_CHG_RECEIVED", 12);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 6, "BSM_DEL_RECEIVED", 13);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 7, "BUM_RECEIVED", 14);
        var unknown = await OldDepartureEventAsync(cs, seed.DepartureBag, 8, "SORTED_BY_HAND", description: "not kept");
        var arrivalUnload = await OldArrivalEventAsync(cs, seed.ArrivalBag, 1, "UNLOAD", deviceId: 9, userName: "ramp", description: "Unloaded from the aircraft");
        await OldArrivalEventAsync(cs, seed.ArrivalBag, 2, "BSM_RECEIVED", 21);
        await OldArrivalEventAsync(cs, seed.ArrivalBag, 3, "BSM_CHG_RECEIVED", 22);
        await OldArrivalEventAsync(cs, seed.ArrivalBag, 4, "BSM_DEL_RECEIVED", 23);

        await MigrateAsync(cs, null);
        Assert.Empty(await EventsAsync(cs));
        var (dep, arr) = ($":D{seed.DepartureFlight}", $":A{seed.ArrivalFlight}");
        Assert.Equal(12, await CopyAsync(cs, batchSize));

        var events = await EventsAsync(cs);
        var departures = events.Where(e => e.Direction == TrackingDirection.Departure).ToList();
        var arrivals = events.Where(e => e.Direction == TrackingDirection.Arrival).ToList();
        Assert.Equal(
            [
                (TrackingEventType.LoadedOnAircraft, TrackingSource.Scan, $"legacy:dep:{load}"),
                (TrackingEventType.LoadedOnAircraft, TrackingSource.Scan, $"legacy:dep:{force}"),
                (TrackingEventType.Offloaded, TrackingSource.Scan, $"legacy:dep:{unload}"),
                (TrackingEventType.BsmReceived, TrackingSource.Bsm, $"11:{_tag}:BsmReceived{dep}"),
                (TrackingEventType.BsmChanged, TrackingSource.Bsm, $"12:{_tag}:BsmChanged{dep}"),
                (TrackingEventType.BsmDeleted, TrackingSource.Bsm, $"13:{_tag}:BsmDeleted{dep}"),
                (TrackingEventType.UnloadRequested, TrackingSource.Bum, $"14:{_tag}:UnloadRequested{dep}"),
                (TrackingEventType.Seen, TrackingSource.System, $"legacy:dep:{unknown}")
            ],
            departures.Select(e => (e.EventType, e.Source, e.SourceKey)));
        Assert.Equal(
            [
                (TrackingEventType.UnloadedFromAircraft, TrackingSource.Scan, $"legacy:arr:{arrivalUnload}"),
                (TrackingEventType.BsmReceived, TrackingSource.Bsm, $"21:{_arrivalTag}:BsmReceived{arr}"),
                (TrackingEventType.BsmChanged, TrackingSource.Bsm, $"22:{_arrivalTag}:BsmChanged{arr}"),
                (TrackingEventType.BsmDeleted, TrackingSource.Bsm, $"23:{_arrivalTag}:BsmDeleted{arr}")
            ],
            arrivals.Select(e => (e.EventType, e.Source, e.SourceKey)));
        // The key is the one the live recorder builds.
        Assert.Equal(BagTrackingEvent.MessageSourceKey(14, _tag, TrackingEventType.UnloadRequested, TrackingDirection.Departure, seed.DepartureFlight),
            departures[6].SourceKey);

        Assert.Equal([null, "Forced", null, null, null, null, null, null], departures.Select(e => e.ResultCode));
        Assert.Equal([null, "LATE", null, null, null, null, null, "SORTED_BY_HAND"], departures.Select(e => e.ReasonCode));
        Assert.All(arrivals, e => Assert.Null(e.ReasonCode));
        Assert.Equal((7, "agent", null), (departures[0].HandheldTerminalId, departures[0].UserName, departures[0].TextMessageId));
        Assert.Equal((9, "ramp"), (arrivals[0].HandheldTerminalId, arrivals[0].UserName));
        Assert.Equal(11L, departures[3].TextMessageId);

        Assert.All(events, e =>
        {
            Assert.Equal((EventOrigin.Legacy, TimeQuality.ReceiptOnly, "AYT"), (e.Origin, e.TimeQuality, e.StationCode));
            Assert.Equal(e.OccurredAtUtc, e.RecordedAtUtc);
            Assert.Null(e.TrackingPointId);
            Assert.Null(e.RawLocation);
        });
        Assert.Equal(_eventTime.AddMinutes(1), departures[0].OccurredAtUtc);
        Assert.All(departures, e => Assert.Equal(
            (_tag, seed.DepartureBag, seed.DepartureFlight, "TK", "400", _departureDay, "CLB", null, null),
            (e.TagNumber, e.DepartureBagId, e.DepartureFlightId, e.AirlineCode!, e.FlightNumber!, e.FlightDate, e.HandlingCompanyCode!, e.ArrivalBagId, e.ArrivalFlightId)));
        Assert.All(arrivals, e => Assert.Equal(
            (_arrivalTag, seed.ArrivalBag, seed.ArrivalFlight, "LH", "100", _arrivalDay, null, null, null),
            (e.TagNumber, e.ArrivalBagId, e.ArrivalFlightId, e.AirlineCode!, e.FlightNumber!, e.FlightDate, e.HandlingCompanyCode, e.DepartureBagId, e.DepartureFlightId)));
        Assert.Equal(12, events.Select(e => e.EventUid).Distinct().Count());

        // The old tables are as they were.
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal((8, 4), (await db.DepartureBagEventSet.CountAsync(Ct), await db.ArrivalBagEventSet.CountAsync(Ct)));
    }

    [Fact(DisplayName = "An empty database migrates and there is nothing to copy")]
    public async Task Empty_database()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();

        Assert.Equal(0, await CopyAsync(cs));
        Assert.Empty(await EventsAsync(cs));
    }

    [Theory(DisplayName = "Old rows of one message get numbered keys, a second run adds nothing, and later rows are picked up")]
    [InlineData(100_000)]
    [InlineData(1)]
    public async Task Duplicates_and_later_rows(int batchSize)
    {
        var cs = await OldDatabaseAsync();
        var seed = await SeedBagsAsync(cs);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 1, "BSM_RECEIVED", 11);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 2, "BSM_RECEIVED", 11);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 3, "LOAD");
        await OldDepartureEventAsync(cs, seed.DepartureBag, 3, "LOAD");
        await MigrateAsync(cs, null);

        Assert.Equal(4, await CopyAsync(cs, batchSize));
        Assert.Equal(0, await CopyAsync(cs, batchSize));

        // What the old code still writes until the recorder takes over.
        await OldDepartureEventAsync(cs, seed.DepartureBag, 4, "BSM_RECEIVED", 11);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 5, "UNLOAD");
        Assert.Equal(2, await CopyAsync(cs, batchSize));
        Assert.Equal(0, await CopyAsync(cs, batchSize));

        var events = await EventsAsync(cs);
        Assert.Equal(
            [$"11:{_tag}:BsmReceived:D{seed.DepartureFlight}", $"11:{_tag}:BsmReceived:D{seed.DepartureFlight}:2", $"11:{_tag}:BsmReceived:D{seed.DepartureFlight}:3"],
            events.Where(e => e.EventType == TrackingEventType.BsmReceived).Select(e => e.SourceKey));
        Assert.Equal(6, events.Count);
    }

    [Fact(DisplayName = "The same message about one tag on two flights gives two keys, not a numbered twin")]
    public async Task One_message_on_two_flights()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var seed = await SeedBagsAsync(cs);
        long otherBag;
        int otherFlight;
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var flight = ArrivalFlight.Create("A2", "LH", "100", "FRA", "FRA", _eventTime, _arrivalDay.AddDays(1), null);
            db.ArrivalFlightSet.Add(flight);
            await db.SaveChangesAsync(Ct);
            var passenger = ArrivalFlightPassenger.Create(flight.Id, "ROE/JANE", "002", "124", "AYT", false, "12B");
            db.ArrivalFlightPassengerSet.Add(passenger);
            await db.SaveChangesAsync(Ct);
            var bag = ArrivalBag.Create(passenger.Id, 'X', "AYT", _arrivalTag, BaggageClass.Economy);
            db.ArrivalBagSet.Add(bag);
            await db.SaveChangesAsync(Ct);
            (otherBag, otherFlight) = (bag.Id, flight.Id);
        }
        await OldArrivalEventAsync(cs, seed.ArrivalBag, 1, "BSM_DEL_RECEIVED", 23);
        await OldArrivalEventAsync(cs, otherBag, 1, "BSM_DEL_RECEIVED", 23);

        Assert.Equal(2, await CopyAsync(cs));

        Assert.Equal(
            [$"23:{_arrivalTag}:BsmDeleted:A{seed.ArrivalFlight}", $"23:{_arrivalTag}:BsmDeleted:A{otherFlight}"],
            (await EventsAsync(cs)).Select(e => e.SourceKey).Order(StringComparer.Ordinal));
    }

    [Fact(DisplayName = "A message the recorder already wrote is not copied again")]
    public async Task Live_event_is_not_doubled()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var seed = await SeedBagsAsync(cs);
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            db.BagTrackingEventSet.Add(Live(TrackingSource.Bsm, BagTrackingEvent.MessageSourceKey(11, _tag, TrackingEventType.BsmReceived, TrackingDirection.Departure,
                seed.DepartureFlight), textMessageId: 11));
            await db.SaveChangesAsync(Ct);
        }
        await OldDepartureEventAsync(cs, seed.DepartureBag, 1, "BSM_RECEIVED", 11);

        Assert.Equal(0, await CopyAsync(cs));
        Assert.Single(await EventsAsync(cs));
    }

    [Fact(DisplayName = "A flight number that may have been cut is left empty; the history stays when the bag and flight are removed")]
    public async Task Cut_number_and_removal()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var seed = await SeedBagsAsync(cs);
        await OldDepartureEventAsync(cs, seed.DepartureBag, 1, "LOAD");
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
            await db.Database.ExecuteSqlRawAsync("""UPDATE ops."DepartureFlight" SET "FlightNumber" = 'TK 10'""", Ct);

        Assert.Equal(1, await CopyAsync(cs));

        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            await db.DepartureBagSet.ExecuteDeleteAsync(Ct);
            await db.DepartureFlightSet.ExecuteDeleteAsync(Ct);
        }
        var copied = Assert.Single(await EventsAsync(cs));
        Assert.Null(copied.FlightNumber);
        Assert.Equal(("TK", seed.DepartureFlight), (copied.AirlineCode, copied.DepartureFlightId));
    }

    [Fact(DisplayName = "A source and source key are stored once")]
    public async Task Source_key_is_unique()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.BagTrackingEventSet.Add(Live(TrackingSource.Scan, "one"));
        db.BagTrackingEventSet.Add(Live(TrackingSource.Manual, "one"));
        await db.SaveChangesAsync(Ct);

        db.BagTrackingEventSet.Add(Live(TrackingSource.Scan, "one"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    private static BagTrackingEvent Live(TrackingSource source, string sourceKey, long? textMessageId = null) => new()
    {
        Source = source,
        SourceKey = sourceKey,
        Origin = EventOrigin.Live,
        TagNumber = _tag,
        Direction = TrackingDirection.Departure,
        StationCode = "AYT",
        EventType = TrackingEventType.BsmReceived,
        OccurredAtUtc = _eventTime,
        RecordedAtUtc = _eventTime,
        TimeQuality = TimeQuality.ReceiptOnly,
        TextMessageId = textMessageId
    };
}
