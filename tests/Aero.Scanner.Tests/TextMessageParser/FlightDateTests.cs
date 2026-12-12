extern alias MigrationsProject;

using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using FlightLocalDateBackfill = MigrationsProject::Aero.Scanner.Migrations.FlightLocalDateBackfill;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>The local date of a BRS flight and how events find their flight by it (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class FlightDateTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateTime _received = new(2026, 11, 11, 8, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ITenantTimeZone Zone(string id) => new TenantTimeZone(new FakeTenant((("SCANNER.TimeZone"), id)), NullLogger<TenantTimeZone>.Instance);

    private static DateTime Utc(int month, int day, int hour, int minute = 0, int year = 2026) => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static ParsedMessageResponse Departure(DateOnly? day, string flightDate, string number = "400", long id = 1) =>
        new(id, id, "BSM", null, 'L', "IST", "TK", number, flightDate, "JFK", true, true, null, [_tag], [],
            new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, _received, FlightDay: day);

    private static ArrivalBaggageEventResponse Arrival(DateOnly? day, string flightDate = "12NOV", string type = "BSM", string origin = "JFK", long id = 1) =>
        new(id, id, type, _received, null, 'X', "IST", "TK", "100", flightDate, origin, 'Y', _tag, null, [],
            type == "BSM" ? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A") : null, null, _received, day);

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ParsedMessageResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance).ApplyBagEventAsync(e, Ct);
    }

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ArrivalBaggageEventResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance).ApplyArrivalBagEventAsync(e, Ct);
    }

    private static async Task SyncAsync(string cs, ITenantTimeZone zone, params SyncedFlight[] flights)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        await new FlightSyncService(db, zone, ScannerPostgresFixture.Inbox(db)).ApplyAsync(flights, Ct);
    }

    private static SyncedFlight Synced(string direction, string remoteId, DateTime scheduledUtc, string number) =>
        new(direction, remoteId, "TK", number, scheduledUtc, null, "JFK", null, null, null, null, null);

    private static async Task SeedArrivalsAsync(string cs, params (string RemoteId, DateOnly LocalDate, string Origin)[] flights)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        foreach (var f in flights)
            db.ArrivalFlightSet.Add(ArrivalFlight.Create(f.RemoteId, "TK", "100", f.Origin, f.Origin,
                f.LocalDate.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), f.LocalDate, null));
        await db.SaveChangesAsync(Ct);
    }

    // The remote ids of the arrival flights that hold a bag.
    private static async Task<List<string>> ArrivalsWithBagAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await db.ArrivalBagSet.Join(db.ArrivalFlightSet, b => b.FlightPassenger.FlightId, f => f.Id, (b, f) => f.RemoteSystemId).ToListAsync(Ct);
    }

    private static async Task<List<string>> DeparturesWithBagAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await db.DepartureBagSet.Join(db.DepartureFlightSet, b => b.FlightPassenger.FlightId, f => f.Id, (b, f) => f.RemoteSystemId).ToListAsync(Ct);
    }

    [Fact(DisplayName = "A departure at 00:30 station time gets the station date, not the UTC date, and a message of that date finds it")]
    public async Task Departure_just_after_midnight()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        // 13 November 00:30 in Istanbul (UTC+3).
        await SyncAsync(cs, Zone("Europe/Istanbul"), Synced(FlightStatusMap.Departure, "D1", Utc(11, 12, 21, 30), "400"));

        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var flight = await db.DepartureFlightSet.SingleAsync(Ct);
            Assert.Equal(new DateOnly(2026, 11, 13), flight.FlightLocalDate);
            Assert.Equal("13NOV", flight.FlightIataDate);
        }

        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Departure(_day, "12NOV")));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Departure(new DateOnly(2026, 11, 13), "13NOV")));
    }

    [Fact(DisplayName = "A flight update that moves the departure past midnight moves the local date too")]
    public async Task Sync_update_moves_the_date()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Zone("Europe/Istanbul"), Synced(FlightStatusMap.Departure, "D1", Utc(11, 12, 8, 0), "400"));
        await SyncAsync(cs, Zone("Europe/Istanbul"), Synced(FlightStatusMap.Departure, "D1", Utc(11, 12, 22, 0), "400"));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var flight = await db.DepartureFlightSet.SingleAsync(Ct);
        Assert.Equal(new DateOnly(2026, 11, 13), flight.FlightLocalDate);
        Assert.Equal("13NOV", flight.FlightIataDate);
    }

    [Fact(DisplayName = "Two departures with one number on consecutive days, and one a year earlier, each get only their own messages")]
    public async Task Departures_on_consecutive_days_and_years()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Zone("Europe/Istanbul"),
            Synced(FlightStatusMap.Departure, "LASTYEAR", Utc(11, 12, 8, year: 2025), "400"),
            Synced(FlightStatusMap.Departure, "DAY12", Utc(11, 12, 8), "400"),
            Synced(FlightStatusMap.Departure, "DAY13", Utc(11, 13, 8), "400"));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Departure(_day.AddDays(1), "13NOV")));
        Assert.Equal(["DAY13"], await DeparturesWithBagAsync(cs));

        var flightOpen = new FlightEventResponse(1, 1, "FOM", _received, null, 'L', "TK", "400", "12NOV", "IST", "JFK", "JFK", "JFK", ["JFK"], _received, _day);
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
            await new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance).ApplyFlightEventAsync(flightOpen, Ct);

        await using var check = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(["DAY12"], await check.DepartureFlightSet.Where(f => f.BaggageState == "OPEN").Select(f => f.RemoteSystemId).ToListAsync(Ct));
    }

    [Fact(DisplayName = "An event without a full date is matched on the ddMMM text")]
    public async Task Without_a_full_date_the_text_is_used()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Zone("Europe/Istanbul"), Synced(FlightStatusMap.Departure, "DAY12", Utc(11, 12, 8), "400"));
        await SeedArrivalsAsync(cs, ("A12", _day, "JFK"), ("A13", _day.AddDays(1), "JFK"));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Departure(null, "12NOV")));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival(null, "13NOV")));
        Assert.Equal(["A13"], await ArrivalsWithBagAsync(cs));
    }

    [Fact(DisplayName = "An overnight arrival is found by the departure date at its origin")]
    public async Task Overnight_arrival()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        // Left on 12 November, lands on 13 November 06:00 in Istanbul.
        await SyncAsync(cs, Zone("Europe/Istanbul"), Synced(FlightStatusMap.Arrival, "A1", Utc(11, 13, 3), "100"));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival(_day)));
        Assert.Equal(["A1"], await ArrivalsWithBagAsync(cs));
    }

    [Fact(DisplayName = "A date-line arrival lands the day before the departure date at its origin")]
    public async Task Date_line_arrival()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        // Left Tokyo on 12 November, lands on 11 November 10:00 in Honolulu.
        await SyncAsync(cs, Zone("Pacific/Honolulu"), Synced(FlightStatusMap.Arrival, "A1", Utc(11, 11, 20), "100"));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival(_day)));
        Assert.Equal(["A1"], await ArrivalsWithBagAsync(cs));
    }

    [Theory(DisplayName = "An arrival is matched from one day before the departure date to two days after it")]
    [InlineData(-2, ApplyOutcome.Deferred)]
    [InlineData(-1, ApplyOutcome.Applied)]
    [InlineData(2, ApplyOutcome.Applied)]
    [InlineData(3, ApplyOutcome.Deferred)]
    public async Task Arrival_window(int daysAfter, ApplyOutcome expected)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedArrivalsAsync(cs, ("A1", _day.AddDays(daysAfter), "JFK"));

        Assert.Equal(expected, await ApplyAsync(cs, Arrival(_day)));
    }

    [Theory(DisplayName = "Of several arrivals the nearest date wins, then the origin, then the later date")]
    [InlineData(0, "LHR", 1, "JFK", "FIRST")]
    [InlineData(1, "LHR", 2, "JFK", "FIRST")]
    [InlineData(-1, "LHR", 1, "JFK", "SECOND")]
    [InlineData(-1, "JFK", 1, "LHR", "FIRST")]
    [InlineData(1, "JFK", -1, "JFK", "FIRST")]
    public async Task Arrival_order(int firstDays, string firstOrigin, int secondDays, string secondOrigin, string expected)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedArrivalsAsync(cs, ("FIRST", _day.AddDays(firstDays), firstOrigin), ("SECOND", _day.AddDays(secondDays), secondOrigin));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival(_day)));
        Assert.Equal([expected], await ArrivalsWithBagAsync(cs));
    }

    [Fact(DisplayName = "An arrival BSM DEL finds its bag although a nearer flight reached the BRS after the bag did")]
    public async Task Del_finds_the_bag_on_a_later_match()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SeedArrivalsAsync(cs, ("NEXTDAY", _day.AddDays(1), "JFK"));
        await ApplyAsync(cs, Arrival(_day));
        await SeedArrivalsAsync(cs, ("SAMEDAY", _day, "JFK"));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival(_day, type: "BSMDEL", id: 2)));
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.True((await db.ArrivalBagSet.SingleAsync(Ct)).IsDeleted);
    }

    [Fact(DisplayName = "The backfill gives old flights their station date once; a second run and flights that have a date are untouched")]
    public async Task Backfill_twice()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Zone("Europe/Istanbul"),
            Synced(FlightStatusMap.Departure, "OLDDEP", Utc(11, 12, 21, 30), "400"),
            Synced(FlightStatusMap.Arrival, "OLDARR", Utc(12, 31, 22), "100"),
            Synced(FlightStatusMap.Departure, "DATED", Utc(11, 12, 21, 30), "401"));
        // As the rows look after the migration: no local date, and the ddMMM of the UTC date.
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE ops."DepartureFlights" SET "FlightLocalDate" = NULL, "FlightIataDate" = '12NOV' WHERE "RemoteSystemId" = 'OLDDEP';
                UPDATE ops."ArrivalFlights" SET "FlightLocalDate" = NULL, "FlightIataDate" = '31DEC';
                UPDATE ops."DepartureFlights" SET "FlightLocalDate" = DATE '2026-11-01' WHERE "RemoteSystemId" = 'DATED';
                """, Ct);
        }

        // A flight without a date is still found by its text.
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Departure(_day, "12NOV")));

        Assert.Equal(2, await BackfillAsync(cs));
        Assert.Equal(0, await BackfillAsync(cs));

        await using var check = ScannerPostgresFixture.CreateContext(cs);
        var departures = await check.DepartureFlightSet.OrderBy(f => f.RemoteSystemId).ToListAsync(Ct);
        Assert.Equal([new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 13)], departures.Select(f => f.FlightLocalDate!.Value));
        Assert.Equal("13NOV", departures[1].FlightIataDate);
        var arrival = await check.ArrivalFlightSet.SingleAsync(Ct);
        Assert.Equal(new DateOnly(2027, 1, 1), arrival.FlightLocalDate);
        Assert.Equal("01JAN", arrival.FlightIataDate);
    }

    private static async Task<int> BackfillAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new FlightLocalDateBackfill(db, Zone("Europe/Istanbul")).RunAsync(Ct);
    }

    [Theory(DisplayName = "The station time zone is SCANNER.TimeZone, else FLIGHT.TimeZone, else UTC with a warning")]
    // 22:30 UTC on 12 November: the next day in Istanbul (UTC+3) and Amsterdam (UTC+1).
    [InlineData("Europe/Istanbul", "America/New_York", 13, 0)]
    [InlineData(null, "Europe/Istanbul", 13, 0)]
    [InlineData("Nowhere/Nothing", "Europe/Istanbul", 13, 1)]
    [InlineData(null, null, 12, 1)]
    public void Time_zone_setting(string? scanner, string? flight, int day, int warnings)
    {
        var logger = new CountingLogger();
        var settings = new List<(string, string)>();
        if (scanner is not null) settings.Add(("SCANNER.TimeZone", scanner));
        if (flight is not null) settings.Add(("FLIGHT.TimeZone", flight));
        var zone = new TenantTimeZone(new FakeTenant([.. settings]), logger);

        Assert.Equal(new DateOnly(2026, 11, day), zone.LocalDate(Utc(11, 12, 22, 30)));
        zone.LocalDate(Utc(11, 12, 22, 30)); // the zone is looked up once
        Assert.Equal(warnings, logger.Warnings);
    }

    private sealed class FakeTenant(params (string Key, string Value)[] settings) : ITenantContext
    {
        public string TenantId => "AYT";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => settings.FirstOrDefault(s => s.Key == key).Value;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(GetSettingValue(key));
        public void Set(TenantInfo tenant) => throw new NotSupportedException();
    }

    private sealed class CountingLogger : ILogger<TenantTimeZone>
    {
        public int Warnings { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
                Warnings++;
        }
    }
}
