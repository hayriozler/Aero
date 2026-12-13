using System.Net;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Contracts.Consts;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>What the handheld endpoints and the baggage messages write to the tracking events (PostgreSQL, Docker).</summary>
// Alone: the endpoints save through the audit interceptor, see ScannerInboxCollection.
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public class TrackingRecorderTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private const string _arrivalTag = "0220999999";
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateTime _received = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ParsedMessageResponse Departure(string type, long id, string number = "TK0400") =>
        new(id, id, type, null, 'L', "AYT", "TK", number, "12NOV", "JFK", true, true, null, [_tag], [],
            type is "BSM" or "BSMCHG" ? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A") : null,
            null, _received, FlightDay: _day);

    private static ArrivalBaggageEventResponse Arrival(string type, long id, DateOnly? day = null) =>
        new(id, id, type, _received, null, 'X', "FRA", "LH", "100", "12NOV", "FRA", 'Y', _arrivalTag, null, [],
            type is "BSM" or "BSMCHG" ? new ParsedPassengerResponse('C', "ROE/JANE", "002", "124", 'Y', null, "12B") : null,
            null, _received, day ?? _day);

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ParsedMessageResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(e, Ct);
    }

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ArrivalBaggageEventResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await ScannerPostgresFixture.Applier(db).ApplyArrivalBagEventAsync(e, Ct);
    }

    private sealed record Flights(int Departure, int Arrival);

    // A departure and an arrival flight, both handled by CLB.
    private async Task<(string Cs, Flights Flights)> DatabaseAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
        var departure = DepartureFlight.Create("D1", "TK", "400", "JFK", "JFK", _received.AddHours(6), _day, null);
        departure.SetHandlingCompany("CLB");
        db.DepartureFlightSet.Add(departure);
        await db.SaveChangesAsync(Ct);
        var arrival = await SeedArrivalAsync(db, 0);
        return (cs, new(departure.Id, arrival));
    }

    private static async Task<int> SeedArrivalAsync(AeroScanDataContext db, int daysAfter)
    {
        var date = _day.AddDays(daysAfter);
        var arrival = ArrivalFlight.Create("A" + daysAfter, "LH", "100", "FRA", "FRA",
            date.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), date, null);
        arrival.SetHandlingCompany("CLB");
        db.ArrivalFlightSet.Add(arrival);
        await db.SaveChangesAsync(Ct);
        return arrival.Id;
    }

    private static async Task<List<BagTrackingEvent>> EventsAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await db.BagTrackingEventSet.AsNoTracking().OrderBy(e => e.Id).ToListAsync(Ct);
    }

    private static async Task<T> QueryAsync<T>(string cs, Func<AeroScanDataContext, Task<T>> query)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await query(db);
    }

    [Fact(DisplayName = "Each handheld operation writes one event with the flight's data; a refused one writes none")]
    public async Task Handheld_operations()
    {
        var (cs, flights) = await DatabaseAsync();
        await ApplyAsync(cs, Departure("BSM", 1));
        await ApplyAsync(cs, Arrival("BSM", 2));
        var handheld = await QueryAsync(cs, async db =>
        {
            var terminal = HandheldTerminal.Create("HHT1", "SN1", "Gate", null);
            db.HandheldTerminalSet.Add(terminal);
            db.SystemConfigurationSet.Add(SystemConfiguration.Create("FORCE_REASON.LATE", "Late bag"));
            await db.SaveChangesAsync(Ct);
            return terminal.Id;
        });
        var bag = await QueryAsync(cs, db => db.DepartureBagSet.Select(b => b.Id).SingleAsync(Ct));
        var arrivalBag = await QueryAsync(cs, db => db.ArrivalBagSet.Select(b => b.Id).SingleAsync(Ct));
        var messages = (await EventsAsync(cs)).Count;

        await using var app = await TrackingApiHost.StartAsync(cs, app =>
        {
            app.MapDepartureBagEndpoints();
            app.MapArrivalBagEndpoints();
        });
        using var client = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "CLB");
        var departures = $"/api/departure/bags/{bag}";
        var arrivals = $"/api/arrival/bags/{arrivalBag}";

        async Task Post(HttpStatusCode expected, string url, object request, int events)
        {
            Assert.Equal(expected, (await client.PostAsJsonAsync(url, request, Ct)).StatusCode);
            Assert.Equal(messages + events, (await EventsAsync(cs)).Count);
        }

        await Post(HttpStatusCode.Conflict, departures + "/load", new LoadBagRequest("hht1", flights.Departure + 1), 0);
        await Post(HttpStatusCode.OK, departures + "/load", new LoadBagRequest("hht1", flights.Departure), 1);
        await Post(HttpStatusCode.Conflict, departures + "/load", new LoadBagRequest("hht1", flights.Departure), 1);
        await Post(HttpStatusCode.OK, departures + "/unload", new UnloadBagRequest("hht1", flights.Departure), 2);
        await Post(HttpStatusCode.Conflict, departures + "/unload", new UnloadBagRequest("hht1", flights.Departure), 2);
        await Post(HttpStatusCode.BadRequest, departures + "/force-load", new ForceLoadBagRequest("NOPE", "hht1", flights.Departure), 2);
        await Post(HttpStatusCode.OK, departures + "/force-load", new ForceLoadBagRequest("late", "hht1", flights.Departure), 3);
        await Post(HttpStatusCode.Conflict, departures + "/force-load", new ForceLoadBagRequest("late", "hht1", flights.Departure), 3);
        await Post(HttpStatusCode.OK, arrivals + "/unload", new UnloadBagRequest("hht1", flights.Arrival), 4);
        await Post(HttpStatusCode.Conflict, arrivals + "/unload", new UnloadBagRequest("hht1", flights.Arrival), 4);

        var scans = (await EventsAsync(cs)).Skip(messages).ToList();
        Assert.Equal(
            [
                (TrackingEventType.LoadedOnAircraft, null, null),
                (TrackingEventType.Offloaded, null, null),
                (TrackingEventType.LoadedOnAircraft, "Forced", "LATE"),
                (TrackingEventType.UnloadedFromAircraft, null, null)
            ],
            scans.Select(e => (e.EventType, e.ResultCode, e.ReasonCode)));
        Assert.All(scans, e =>
        {
            Assert.Equal((TrackingSource.Scan, EventOrigin.Live, TimeQuality.ReceiptOnly, "AYT", "CLB", _day),
                (e.Source, e.Origin, e.TimeQuality, e.StationCode, e.HandlingCompanyCode!, e.FlightDate!.Value));
            Assert.Equal((handheld, "agent", null), (e.HandheldTerminalId!.Value, e.UserName!, e.TextMessageId));
            Assert.Equal(e.OccurredAtUtc, e.RecordedAtUtc);
        });
        Assert.All(scans.Take(3), e => Assert.Equal((_tag, bag, flights.Departure, "TK", "400", null, null),
            (e.TagNumber, e.DepartureBagId!.Value, e.DepartureFlightId!.Value, e.AirlineCode!, e.FlightNumber!, e.ArrivalBagId, e.ArrivalFlightId)));
        Assert.Equal((_arrivalTag, arrivalBag, flights.Arrival, "LH", "100", null, null),
            (scans[3].TagNumber, scans[3].ArrivalBagId!.Value, scans[3].ArrivalFlightId!.Value, scans[3].AirlineCode!, scans[3].FlightNumber!,
                scans[3].DepartureBagId, scans[3].DepartureFlightId));
        Assert.Equal(4, scans.Select(e => e.SourceKey).Distinct().Count());

        Assert.Equal(DepartureBaggageStatus.ForceLoaded,
            await QueryAsync(cs, db => db.DepartureBagSet.Select(b => b.DepartureBaggageStatus).SingleAsync(Ct)));
        Assert.Equal(ArrivalBaggageStatus.Arrived,
            await QueryAsync(cs, db => db.ArrivalBagSet.Select(b => b.ArrivalBaggageStatus).SingleAsync(Ct)));
        // The old history tables are no longer written.
        Assert.Equal((0, 0), await QueryAsync(cs, async db =>
            (await db.DepartureBagEventSet.CountAsync(Ct), await db.ArrivalBagEventSet.CountAsync(Ct))));
    }

    [Fact(DisplayName = "A message writes one event with the flight's number, not its own spelling; applied again it writes none")]
    public async Task Message_events_and_replay()
    {
        var (cs, flights) = await DatabaseAsync();

        foreach (var message in new[] { Departure("BSM", 1), Departure("BSMCHG", 2), Departure("BUM", 3), Departure("BSMDEL", 4) })
        {
            Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, message));
            Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, message));
        }
        // A BUM for a bag that cannot be unloaded changes nothing and writes nothing.
        await ApplyAsync(cs, Departure("BUM", 5));

        var events = await EventsAsync(cs);
        Assert.Equal(
            [
                (TrackingSource.Bsm, TrackingEventType.BsmReceived, $"1:{_tag}:BsmReceived:D{flights.Departure}"),
                (TrackingSource.Bsm, TrackingEventType.BsmChanged, $"2:{_tag}:BsmChanged:D{flights.Departure}"),
                (TrackingSource.Bum, TrackingEventType.UnloadRequested, $"3:{_tag}:UnloadRequested:D{flights.Departure}"),
                (TrackingSource.Bsm, TrackingEventType.BsmDeleted, $"4:{_tag}:BsmDeleted:D{flights.Departure}")
            ],
            events.Select(e => (e.Source, e.EventType, e.SourceKey)));
        var bag = await QueryAsync(cs, db => db.DepartureBagSet.Select(b => b.Id).SingleAsync(Ct));
        Assert.All(events, e =>
        {
            Assert.Equal((bag, "TK", "400", "CLB", "AYT"),
                (e.DepartureBagId!.Value, e.AirlineCode!, e.FlightNumber!, e.HandlingCompanyCode!, e.StationCode));
            Assert.Equal(_received, e.OccurredAtUtc);
            Assert.NotEqual(e.OccurredAtUtc, e.RecordedAtUtc);
            Assert.Null(e.UserName);
        });
        Assert.Equal([1L, 2, 3, 4], events.Select(e => e.TextMessageId!.Value));
    }

    [Fact(DisplayName = "Events recorded before their bag was known get its id when a BSM brings it; other flights' events do not")]
    public async Task Orphan_events_are_linked()
    {
        var (cs, flights) = await DatabaseAsync();
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var departure = await db.DepartureFlightSet.SingleAsync(Ct);
            var arrival = await db.ArrivalFlightSet.SingleAsync(Ct);
            var recorder = ScannerPostgresFixture.Recorder(db);
            var seen = new TrackingFact(TrackingSource.Bpm, TrackingEventType.Seen, _tag, TrackingDirection.Departure)
            {
                Flight = departure,
                SourceKey = "seen"
            };
            Assert.True(await recorder.RecordAsync(seen, Ct));
            // The same fact again, before and after it is saved.
            Assert.False(await recorder.RecordAsync(seen, Ct));
            await db.SaveChangesAsync(Ct);
            Assert.False(await recorder.RecordAsync(seen, Ct));
            await recorder.RecordAsync(seen with { SourceKey = "no-flight", Flight = null }, Ct);
            await recorder.RecordAsync(seen with { SourceKey = "arrival", TagNumber = _arrivalTag, Direction = TrackingDirection.Arrival, Flight = arrival }, Ct);
            await db.SaveChangesAsync(Ct);
        }

        await ApplyAsync(cs, Departure("BSM", 1));
        await ApplyAsync(cs, Arrival("BSM", 2));

        var bag = await QueryAsync(cs, db => db.DepartureBagSet.Select(b => b.Id).SingleAsync(Ct));
        var arrivalBag = await QueryAsync(cs, db => db.ArrivalBagSet.Select(b => b.Id).SingleAsync(Ct));
        var events = (await EventsAsync(cs)).ToDictionary(e => e.SourceKey);
        Assert.Equal(5, events.Count);
        Assert.Equal((bag, flights.Departure), (events["seen"].DepartureBagId!.Value, events["seen"].DepartureFlightId!.Value));
        Assert.Null(events["no-flight"].DepartureBagId);
        Assert.Equal((arrivalBag, null), (events["arrival"].ArrivalBagId!.Value, events["arrival"].DepartureBagId));
    }

    [Fact(DisplayName = "One message that withdraws two arrival bags of a tag writes an event for each")]
    public async Task Two_arrival_bags_withdrawn_by_one_message()
    {
        var (cs, flights) = await DatabaseAsync();
        var third = await QueryAsync(cs, db => SeedArrivalAsync(db, 2));
        await ApplyAsync(cs, Arrival("BSM", 1));
        await ApplyAsync(cs, Arrival("BSM", 2, _day.AddDays(2)));
        var second = await QueryAsync(cs, db => SeedArrivalAsync(db, 1));
        await QueryAsync(cs, async db =>
        {
            db.ArrivalDayOffsetSet.Add(ArrivalDayOffset.Create("LH", "100", 1));
            return await db.SaveChangesAsync(Ct);
        });

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival("BSMCHG", 3)));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Arrival("BSMCHG", 3)));

        var events = (await EventsAsync(cs)).Where(e => e.TextMessageId == 3).ToList();
        Assert.Equal(
            new[]
            {
                (TrackingEventType.BsmDeleted, flights.Arrival), (TrackingEventType.BsmDeleted, third), (TrackingEventType.BsmChanged, second)
            }.OrderBy(e => e.Item2),
            events.Select(e => (e.EventType, e.ArrivalFlightId!.Value)).OrderBy(e => e.Value));
    }

    [Fact(DisplayName = "Without an airport code for the station, or with a number that may have been cut, the event is still written")]
    public async Task Missing_station_and_cut_number()
    {
        var (cs, _) = await DatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        await db.Database.ExecuteSqlRawAsync("""UPDATE ops."DepartureFlights" SET "FlightNumber" = 'TK 10'""", Ct);
        var recorder = ScannerPostgresFixture.Recorder(db, homeAirport: "");

        await recorder.RecordAsync(new TrackingFact(TrackingSource.Manual, TrackingEventType.Seen, _tag, TrackingDirection.Departure)
        {
            Flight = await db.DepartureFlightSet.SingleAsync(Ct)
        }, Ct);
        await db.SaveChangesAsync(Ct);

        var written = Assert.Single(await EventsAsync(cs));
        Assert.Equal((string.Empty, null, "TK"), (written.StationCode, written.FlightNumber, written.AirlineCode));
    }
}
