using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>What a BPM says happened, and when (no database).</summary>
public class BpmMappingTests
{
    private static readonly DateTime _received = new(2027, 2, 5, 23, 30, 0, DateTimeKind.Utc);

    private static TrackingPoint Point(TrackingPointType type, bool load = false) =>
        TrackingPoint.Create("AYT", null, "P1", "Point", type, TrackingStage.None, TrackingDirection.Both, false, load);

    [Theory(DisplayName = "The status code goes first, then the point, then the load unit")]
    // status, point, counts as load, arrival, unit, compartment, container scans load, expected
    [InlineData("NAL", TrackingPointType.Aircraft, false, false, true, true, true, TrackingEventType.NotLoaded)]
    [InlineData("OFF", TrackingPointType.Aircraft, false, false, true, true, false, TrackingEventType.Offloaded)]
    [InlineData("UNS", null, false, false, false, false, false, TrackingEventType.NotSeen)]
    [InlineData("OND", TrackingPointType.ClaimBelt, false, false, true, true, true, TrackingEventType.Seen)]
    [InlineData("ONA", null, false, false, false, true, false, TrackingEventType.Seen)]
    [InlineData(null, TrackingPointType.CheckIn, false, false, false, false, false, TrackingEventType.Accepted)]
    [InlineData(null, TrackingPointType.BagDrop, false, false, false, false, false, TrackingEventType.Accepted)]
    [InlineData(null, TrackingPointType.Screening, false, false, false, false, false, TrackingEventType.Screened)]
    [InlineData(null, TrackingPointType.Sorter, false, false, false, false, false, TrackingEventType.Sorted)]
    [InlineData(null, TrackingPointType.MakeUp, false, false, true, true, true, TrackingEventType.Sorted)]
    [InlineData(null, TrackingPointType.MakeUp, true, false, false, false, false, TrackingEventType.LoadedOnAircraft)]
    [InlineData(null, TrackingPointType.ContainerBuild, false, false, false, false, false, TrackingEventType.Containerised)]
    [InlineData(null, TrackingPointType.ContainerBuild, false, false, false, false, true, TrackingEventType.LoadedOnAircraft)]
    [InlineData(null, TrackingPointType.Aircraft, false, false, false, false, false, TrackingEventType.LoadedOnAircraft)]
    [InlineData(null, TrackingPointType.Aircraft, false, true, false, false, false, TrackingEventType.UnloadedFromAircraft)]
    [InlineData(null, TrackingPointType.ArrivalUnload, false, true, false, false, false, TrackingEventType.UnloadedFromAircraft)]
    [InlineData(null, TrackingPointType.TransferExchange, false, false, false, false, false, TrackingEventType.TransferAcquired)]
    [InlineData(null, TrackingPointType.TransferExchange, false, true, false, false, false, TrackingEventType.TransferDelivered)]
    [InlineData(null, TrackingPointType.ClaimBelt, false, true, false, false, false, TrackingEventType.DeliveredToArrivals)]
    [InlineData(null, TrackingPointType.SpecialClaim, false, true, false, false, false, TrackingEventType.DeliveredToArrivals)]
    [InlineData(null, null, false, false, true, true, false, TrackingEventType.LoadedOnAircraft)]
    [InlineData(null, null, false, false, false, true, false, TrackingEventType.LoadedOnAircraft)]
    [InlineData(null, null, false, false, true, false, false, TrackingEventType.Containerised)]
    [InlineData(null, null, false, false, true, false, true, TrackingEventType.LoadedOnAircraft)]
    [InlineData(null, null, false, false, false, false, true, TrackingEventType.Seen)]
    // Arriving: a load unit is never a load.
    [InlineData(null, null, false, true, true, true, false, TrackingEventType.Containerised)]
    [InlineData(null, null, false, true, true, true, true, TrackingEventType.Containerised)]
    [InlineData(null, null, false, true, false, true, false, TrackingEventType.Containerised)]
    [InlineData(null, null, false, true, false, true, true, TrackingEventType.Containerised)]
    [InlineData(null, null, false, true, true, false, false, TrackingEventType.Containerised)]
    [InlineData(null, null, false, true, true, false, true, TrackingEventType.Containerised)]
    [InlineData(null, TrackingPointType.ContainerBuild, false, true, true, true, true, TrackingEventType.Containerised)]
    [InlineData(null, TrackingPointType.MakeUp, true, true, true, true, true, TrackingEventType.Sorted)]
    [InlineData("NAL", null, false, true, true, true, true, TrackingEventType.NotLoaded)]
    [InlineData("OFF", null, false, true, true, true, true, TrackingEventType.Offloaded)]
    public void Event_type(string? status, TrackingPointType? point, bool countsAsLoad, bool arrival, bool unit, bool compartment,
        bool containerLoads, TrackingEventType expected) =>
        Assert.Equal(expected, BpmEventMapper.EventTypeOf(status, point is { } type ? Point(type, countsAsLoad) : null,
            arrival ? TrackingDirection.Arrival : TrackingDirection.Departure, unit, compartment, containerLoads));

    [Theory(DisplayName = "The .J time is the station's (L) or UTC (Z), in the year nearest to the receipt; unreadable gives nothing")]
    // Europe/Istanbul is UTC+3.
    [InlineData("06FEB", "0130L", "2027-02-05T22:30:00")]
    [InlineData("05FEB", "1059L", "2027-02-05T07:59:00")]
    [InlineData("05FEB", "1059Z", "2027-02-05T10:59:00")]
    [InlineData("05FEB", "105930Z", "2027-02-05T10:59:30")]
    [InlineData("31DEC", "2330Z", "2026-12-31T23:30:00")]
    [InlineData("05FEB", "2559L", null)]
    [InlineData("05FEB", "1059", null)]
    [InlineData("30FEB", "1059L", null)]
    [InlineData(null, "1059L", null)]
    [InlineData("05FEB", null, null)]
    public void Processed_time(string? date, string? time, string? expected)
    {
        var zone = new TenantTimeZone(new Zone("Europe/Istanbul"), Microsoft.Extensions.Logging.Abstractions.NullLogger<TenantTimeZone>.Instance);
        var actual = BpmEventMapper.ProcessedUtc(date, time, _received, zone);
        Assert.Equal(expected, actual?.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(actual is null || actual.Value.Kind == DateTimeKind.Utc);
    }

    private sealed class Zone(string id) : Aero.Shared.Application.Tenancy.ITenantContext
    {
        public string TenantId => "AYT";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => key == "SCANNER.TimeZone" ? id : null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(GetSettingValue(key));
        public void Set(Aero.Shared.Contracts.Tenancy.TenantInfo tenant) => throw new NotSupportedException();
    }
}

/// <summary>BPMs through the real parser and the BRS handlers to tracking events (PostgreSQL, Docker).</summary>
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public class BpmHandlerTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static readonly DateOnly _day = new(2027, 2, 5);
    private static readonly DateTime _received = new(2027, 2, 5, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Bpm(params string[] body) => string.Join("\n", ["BPM", ".V/1LOSL", .. body, "ENDBPM"]);

    private static string Bsm(string tag, string flight = "SK4416") =>
        string.Join("\n", "BSM", ".V/1LAYT", $".F/{flight}/05FEB/TOS", $".N/{tag}001", ".S/Y/12A/C/001", ".P/DOE/JOHN", "ENDBSM");

    // The complete example of the owner's sample file, as it stands there.
    private static readonly string _reference = Bpm(".J/S/BGFUSION/CI621/05FEB/1059L/LB9/LB9", ".F/SK4416/05FEB/TOS",
        ".N/0117814872001", ".R/DIVERTEDOK", ".X//CLR///HBS302/HBSLEVEL1");

    private async Task<string> DatabaseAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
        foreach (var (number, destination) in new[] { ("4416", "TOS"), ("999", "LHR") })
        {
            var flight = DepartureFlight.Create("D" + number, "SK", number, destination, destination, _received.AddHours(6), _day, null);
            flight.SetHandlingCompany("CLB");
            db.DepartureFlightSet.Add(flight);
        }
        var arrival = ArrivalFlight.Create("A1", "LH", "100", "FRA", "FRA", _received.AddHours(-2), _day, null);
        db.ArrivalFlightSet.Add(arrival);
        await db.SaveChangesAsync(Ct);
        return cs;
    }

    private static async Task<List<ApplyOutcome>> ApplyAsync(string cs,
        (List<ParsedMessageResponse> Departures, List<ArrivalBaggageEventResponse> Arrivals) events)
    {
        List<ApplyOutcome> outcomes = [];
        foreach (var e in events.Departures)
        {
            await using var db = ScannerPostgresFixture.CreateContext(cs);
            outcomes.Add(await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(e, Ct));
        }
        foreach (var e in events.Arrivals)
        {
            await using var db = ScannerPostgresFixture.CreateContext(cs);
            outcomes.Add(await ScannerPostgresFixture.Applier(db).ApplyArrivalBagEventAsync(e, Ct));
        }
        return outcomes;
    }

    private static async Task<List<BagTrackingEvent>> EventsAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await db.BagTrackingEventSet.AsNoTracking().OrderBy(e => e.Id).ToListAsync(Ct);
    }

    private static async Task<int> AddPointAsync(string cs, TrackingPointType type, string alias, TrackingStage stage = TrackingStage.None)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var point = TrackingPoint.Create("AYT", null, alias, alias, type, stage, TrackingDirection.Both, false, false);
        db.TrackingPointSet.Add(point);
        await db.SaveChangesAsync(Ct);
        db.TrackingPointAliasSet.Add(TrackingPointAlias.Create(point.Id, alias));
        await db.SaveChangesAsync(Ct);
        return point.Id;
    }

    private static async Task SettingAsync(string cs, string value)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.SystemConfigurationSet.Add(SystemConfiguration.Create(ScannerSettingKeys.ContainerLoads, value));
        await db.SaveChangesAsync(Ct);
    }

    [Fact(DisplayName = "The reference example becomes one event with the reader's time, location and screening result")]
    public async Task Reference_example()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();

        Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, await parser.SendAsync(_reference, _received)));

        var e = Assert.Single(await EventsAsync(cs));
        Assert.Equal((TrackingSource.Bpm, TrackingEventType.Seen, "0117814872", TrackingDirection.Departure), (e.Source, e.EventType, e.TagNumber, e.Direction));
        Assert.Equal(("SK", "4416", _day, "CLB"), (e.AirlineCode, e.FlightNumber, e.FlightDate, e.HandlingCompanyCode));
        // The test station has no time zone setting, so the local time is taken as UTC.
        Assert.Equal((new DateTime(2027, 2, 5, 10, 59, 0, DateTimeKind.Utc), TimeQuality.Message), (e.OccurredAtUtc, e.TimeQuality));
        Assert.Equal(("LB9", null, "CLR", "BGFUSION"), (e.RawLocation, e.TrackingPointId, e.ResultCode, e.UserName));
        Assert.Null(e.DepartureBagId);
    }

    [Fact(DisplayName = "The sample file's BPMs give one event per message, on the flight of the message, and change no bag")]
    public async Task Sample_shapes()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();
        // The samples without their placeholder lines; the first ten digits tell the bags apart, the last three are the count.
        (string Flight, string[] Extra)[] samples =
        [
            ("SK4416/05FEB/TOS", []), ("SK4416/05FEB/TOS", [".R/<AGREED IRREGULARITY DATA>"]),
            ("SK999/05FEB/LHR", [".R/<AGREED WRONG FLIGHT DATA>"])
        ];
        var serial = 814901;
        foreach (var (flight, extra) in samples)
        {
            var events = await parser.SendAsync(Bpm([$".F/{flight}", $".N/0117{serial++}001", .. extra]), _received);
            Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, events));
        }

        var recorded = await EventsAsync(cs);
        Assert.Equal(["4416", "4416", "999"], recorded.Select(e => e.FlightNumber));
        Assert.All(recorded, e => Assert.Equal((TrackingEventType.Seen, TimeQuality.ReceiptOnly, _received), (e.EventType, e.TimeQuality, e.OccurredAtUtc)));
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(0, await db.DepartureBagSet.CountAsync(Ct));
    }

    [Fact(DisplayName = "The repository's RP 1745 samples give the status codes, the load unit and the sequence")]
    public async Task Rp1745_shapes()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();
        var events = await parser.SendAsync(Bpm(".F/SK4416/05FEB/TOS", ".U/AVE1234SK", ".N/0117814911001", ".Q/006",
            ".B/NAL/0117814912001"), _received);
        Assert.Equal([ApplyOutcome.Applied, ApplyOutcome.Applied], await ApplyAsync(cs, events));

        var recorded = await EventsAsync(cs);
        var loaded = Assert.Single(recorded, e => e.TagNumber == "0117814911");
        var missed = Assert.Single(recorded, e => e.TagNumber == "0117814912");
        Assert.Equal((TrackingEventType.Containerised, "AVE1234SK", "006"), (loaded.EventType, loaded.ContainerCode, loaded.LoadSequence));
        // The unit in force when the .B came is not one the bag was in.
        Assert.Equal((TrackingEventType.NotLoaded, "NAL", null), (missed.EventType, missed.ResultCode, missed.ContainerCode));
    }

    [Fact(DisplayName = "Applying a BPM again adds nothing, also after its location got a point and the container setting changed")]
    public async Task Replay_adds_nothing()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();
        var events = await parser.SendAsync(Bpm(".J/S//CI621/05FEB/1059L/LB9", ".F/SK4416/05FEB/TOS", ".U/AVE1234SK",
            ".N/0117814920001", ".Q/001"), _received);
        await ApplyAsync(cs, events);
        await AddPointAsync(cs, TrackingPointType.MakeUp, "LB9");
        await SettingAsync(cs, "true");

        Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, events));

        Assert.Equal(TrackingEventType.Containerised, Assert.Single(await EventsAsync(cs)).EventType);
    }

    [Fact(DisplayName = "A mapped location gives the event its point and type")]
    public async Task Mapped_location()
    {
        var cs = await DatabaseAsync();
        var point = await AddPointAsync(cs, TrackingPointType.MakeUp, "LB9");
        await using var parser = new ParserChain();

        await ApplyAsync(cs, await parser.SendAsync(_reference, _received));

        var e = Assert.Single(await EventsAsync(cs));
        Assert.Equal((TrackingEventType.Sorted, point, "LB9"), (e.EventType, e.TrackingPointId, e.RawLocation));
    }

    [Theory(DisplayName = "A container scan counts as loaded only where the site says so")]
    [InlineData(null, TrackingEventType.Containerised)]
    [InlineData("false", TrackingEventType.Containerised)]
    [InlineData("TRUE", TrackingEventType.LoadedOnAircraft)]
    public async Task Container_setting(string? setting, TrackingEventType expected)
    {
        var cs = await DatabaseAsync();
        if (setting is not null)
            await SettingAsync(cs, setting);
        await using var parser = new ParserChain();

        await ApplyAsync(cs, await parser.SendAsync(Bpm(".F/SK4416/05FEB/TOS", ".U/AVE1234SK", ".N/0117814921001", ".Q/001"), _received));

        Assert.Equal(expected, Assert.Single(await EventsAsync(cs)).EventType);
    }

    [Fact(DisplayName = "A BPM for an unknown bag is recorded and linked when the BSM arrives; the BSM's status is not changed by later BPMs")]
    public async Task Unknown_bag_then_bsm()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();
        await ApplyAsync(cs, await parser.SendAsync(Bpm(".F/SK4416/05FEB/TOS", ".N/0117814930001"), _received));
        Assert.Null(Assert.Single(await EventsAsync(cs)).DepartureBagId);

        Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, await parser.SendAsync(Bsm("0117814930"), _received.AddMinutes(1))));
        long bag;
        DepartureBaggageStatus status;
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var found = await db.DepartureBagSet.Select(b => new { b.Id, b.DepartureBaggageStatus }).SingleAsync(Ct);
            (bag, status) = (found.Id, found.DepartureBaggageStatus);
        }
        Assert.All(await EventsAsync(cs), e => Assert.Equal(bag, e.DepartureBagId));

        await ApplyAsync(cs, await parser.SendAsync(Bpm(".F/SK4416/05FEB/TOS", ".B/OFF/0117814930001"), _received.AddMinutes(2)));

        var last = (await EventsAsync(cs))[^1];
        Assert.Equal((TrackingEventType.Offloaded, bag), (last.EventType, last.DepartureBagId));
        await using var check = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(status, await check.DepartureBagSet.Select(b => b.DepartureBaggageStatus).SingleAsync(Ct));
    }

    [Fact(DisplayName = "A BPM whose flight is missing waits; without a flight it is recorded against the tag; a container move is skipped")]
    public async Task Flight_cases()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();

        Assert.Equal([ApplyOutcome.Deferred],
            await ApplyAsync(cs, await parser.SendAsync(Bpm(".F/SK123/05FEB/TOS", ".N/0117814940001"), _received)));
        Assert.Empty(await EventsAsync(cs));

        Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, await parser.SendAsync(Bpm(".N/0117814941001"), _received)));
        var e = Assert.Single(await EventsAsync(cs));
        Assert.Equal(("0117814941", null, null, null), (e.TagNumber, e.FlightNumber, e.DepartureFlightId, e.HandlingCompanyCode));

        Assert.Equal([ApplyOutcome.Skipped],
            await ApplyAsync(cs, await parser.SendAsync(Bpm(".F/SK4416/05FEB/TOS", ".U/AVE1234SK"), _received)));
    }

    [Fact(DisplayName = "A BPM with consecutive tags on two flights gives one event per bag and flight")]
    public async Task Two_flights()
    {
        var cs = await DatabaseAsync();
        await using var parser = new ParserChain();
        var events = await parser.SendAsync(
            Bpm(".F/SK4416/05FEB/TOS", ".N/0117814950002", ".F/SK999/05FEB/LHR", ".N/0117814950001"), _received);

        Assert.All(await ApplyAsync(cs, events), o => Assert.Equal(ApplyOutcome.Applied, o));
        await ApplyAsync(cs, events);

        Assert.Equal(
            [("0117814950", "4416"), ("0117814950", "999"), ("0117814951", "4416")],
            (await EventsAsync(cs)).Select(e => (e.TagNumber, e.FlightNumber!)).Order());
    }

    [Fact(DisplayName = "An arrival BPM is recorded on the arrival flight; the BSM that follows links it")]
    public async Task Arrival_side()
    {
        var cs = await DatabaseAsync();
        await AddPointAsync(cs, TrackingPointType.ClaimBelt, "BELT3");
        await using var parser = new ParserChain();
        var events = await parser.SendAsync(Bpm(".J/S//CI621/05FEB/1130Z/BELT3", ".I/LH100/05FEB/FRA", ".N/0117814960001"), _received);
        Assert.Single(events.Arrivals);

        Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, events));
        var bsm = string.Join("\n", "BSM", ".V/1XAYT", ".I/LH100/05FEB/FRA/Y", ".N/0117814960001", ".P/DOE/JOHN", "ENDBSM");
        Assert.Equal([ApplyOutcome.Applied], await ApplyAsync(cs, await parser.SendAsync(bsm, _received.AddMinutes(1))));

        var recorded = await EventsAsync(cs);
        var bpm = recorded[0];
        Assert.Equal((TrackingEventType.DeliveredToArrivals, TrackingDirection.Arrival, "100"), (bpm.EventType, bpm.Direction, bpm.FlightNumber));
        Assert.All(recorded, e => Assert.NotNull(e.ArrivalBagId));
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(ArrivalBaggageStatus.Waiting, await db.ArrivalBagSet.Select(b => b.ArrivalBaggageStatus).SingleAsync(Ct));
    }
}
