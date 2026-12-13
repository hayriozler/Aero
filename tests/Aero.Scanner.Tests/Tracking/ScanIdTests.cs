using System.Net;
using System.Text.Json;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Enums;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Shared.Messaging;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using CompanyType = Aero.Scanner.Domain.Enums.CompanyType;
using SystemDefinedRoles = Aero.Scanner.Contracts.Consts.SystemDefinedRoles;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>Handheld requests that carry a scan id are applied once (PostgreSQL, Docker).</summary>
// Alone: the endpoints save through the audit interceptor, see ScannerInboxCollection.
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public class ScanIdTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private const string _arrivalTag = "0220999999";
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateTime _received = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Seed(string Cs, int Flight, int ArrivalFlight, long Bag, long ArrivalBag, int MessageEvents);

    // A departure and an arrival flight handled by CLB, with one bag each.
    private async Task<Seed> SeedAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        int flight, arrivalFlight;
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
            var departure = DepartureFlight.Create("D1", "TK", "400", "JFK", "JFK", _received.AddHours(6), _day, null);
            departure.SetHandlingCompany("CLB");
            db.DepartureFlightSet.Add(departure);
            var arrival = ArrivalFlight.Create("A1", "LH", "100", "FRA", "FRA", _received.AddHours(1), _day, null);
            arrival.SetHandlingCompany("CLB");
            db.ArrivalFlightSet.Add(arrival);
            db.SystemConfigurationSet.Add(SystemConfiguration.Create("FORCE_REASON.LATE", "Late bag"));
            await db.SaveChangesAsync(Ct);
            (flight, arrivalFlight) = (departure.Id, arrival.Id);
        }

        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(new ParsedMessageResponse(1, 1, "BSM", null, 'L', "AYT", "TK",
                "TK0400", "12NOV", "JFK", true, true, null, [_tag], [],
                new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, _received, FlightDay: _day), Ct);
        }

        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            await ScannerPostgresFixture.Applier(db).ApplyArrivalBagEventAsync(new ArrivalBaggageEventResponse(2, 2, "BSM", _received, null,
                'X', "FRA", "LH", "100", "12NOV", "FRA", 'Y', _arrivalTag, null, [],
                new ParsedPassengerResponse('C', "ROE/JANE", "002", "124", 'Y', null, "12B"), null, _received, _day), Ct);
        }

        await using var read = ScannerPostgresFixture.CreateContext(cs);
        return new(cs, flight, arrivalFlight,
            await read.DepartureBagSet.Select(b => b.Id).SingleAsync(Ct),
            await read.ArrivalBagSet.Select(b => b.Id).SingleAsync(Ct),
            await read.BagTrackingEventSet.CountAsync(Ct));
    }

    private static Task<WebApplication> StartAsync(Seed seed) => TrackingApiHost.StartAsync(seed.Cs, app =>
    {
        app.MapDepartureBagEndpoints();
        app.MapArrivalBagEndpoints();
    });

    private static HttpClient Handheld(WebApplication app, string? device = "HHT1") =>
        TrackingApiHost.Client(app, SystemDefinedRoles.BaggageAgent, "CLB", device);

    private static async Task<List<BagTrackingEvent>> ScansAsync(Seed seed)
    {
        await using var db = ScannerPostgresFixture.CreateContext(seed.Cs);
        return await db.BagTrackingEventSet.AsNoTracking().OrderBy(e => e.Id).Skip(seed.MessageEvents).ToListAsync(Ct);
    }

    private static async Task<List<InboxMessage>> ReceiptsAsync(Seed seed)
    {
        await using var db = ScannerPostgresFixture.CreateContext(seed.Cs);
        return await db.InboxMessageSet.AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
    }

    private static async Task<DepartureBaggageStatus> StatusAsync(Seed seed)
    {
        await using var db = ScannerPostgresFixture.CreateContext(seed.Cs);
        return (DepartureBaggageStatus)await db.DepartureBagSet.Where(b => b.Id == seed.Bag).Select(b => (int)b.DepartureBaggageStatus).SingleAsync(Ct);
    }

    private static async Task<BagSearchResultDto> OkBagAsync(HttpClient client, string url, object request)
    {
        using var response = await client.PostAsJsonAsync(url, request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BagSearchResultDto>(_json, Ct))!;
    }

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, string url, object request)
    {
        using var response = await client.PostAsJsonAsync(url, request, Ct);
        return response.StatusCode;
    }

    [Fact(DisplayName = "A repeated load answers 200 with the bag, adds no event and keeps one receipt for the token's device")]
    public async Task Repeated_load()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var url = $"/api/departure/bags/{seed.Bag}/load";
        // The device in the body is not the one that counts when the token names one.
        var request = new LoadBagRequest("other", seed.Flight, Guid.NewGuid());

        var first = await OkBagAsync(client, url, request);
        var repeat = await OkBagAsync(client, url, request);

        Assert.Equal(first, repeat);
        Assert.Equal(DepartureBaggageStatus.Loaded, repeat.Status);
        Assert.Equal(TrackingEventType.LoadedOnAircraft, Assert.Single(await ScansAsync(seed)).EventType);
        var receipt = Assert.Single(await ReceiptsAsync(seed));
        Assert.Equal(("device:HHT1", request.ScanId!.Value, "scan.load", $"departure:{seed.Bag}", InboxStatus.Processed),
            (receipt.Source, receipt.MessageId, receipt.Type, receipt.OrderingKey, receipt.Status));
        Assert.DoesNotContain("DOE", receipt.Payload);
    }

    [Fact(DisplayName = "A repeat after the bag moved on returns it as it is now and changes nothing")]
    public async Task Repeat_after_the_bag_moved_on()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var bag = $"/api/departure/bags/{seed.Bag}";
        var load = new LoadBagRequest("HHT1", seed.Flight, Guid.NewGuid());
        var unload = new UnloadBagRequest("HHT1", seed.Flight, Guid.NewGuid());
        var force = new ForceLoadBagRequest("late", "HHT1", seed.Flight, Guid.NewGuid());

        await OkBagAsync(client, bag + "/load", load);
        await OkBagAsync(client, bag + "/unload", unload);
        Assert.Equal(DepartureBaggageStatus.UnLoaded, (await OkBagAsync(client, bag + "/load", load)).Status);
        await OkBagAsync(client, bag + "/force-load", force);
        Assert.Equal(DepartureBaggageStatus.ForceLoaded, (await OkBagAsync(client, bag + "/unload", unload)).Status);
        Assert.Equal(DepartureBaggageStatus.ForceLoaded, (await OkBagAsync(client, bag + "/force-load", force)).Status);

        Assert.Equal(DepartureBaggageStatus.ForceLoaded, await StatusAsync(seed));
        Assert.Equal(3, (await ScansAsync(seed)).Count);
        Assert.Equal(3, (await ReceiptsAsync(seed)).Count);
    }

    [Fact(DisplayName = "A repeated arrival unload answers 200 and adds no event")]
    public async Task Repeated_arrival_unload()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var url = $"/api/arrival/bags/{seed.ArrivalBag}/unload";
        var request = new UnloadBagRequest("HHT1", seed.ArrivalFlight, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, url, request));
        using var repeat = await client.PostAsJsonAsync(url, request, Ct);

        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal(ArrivalBaggageStatus.Arrived, (await repeat.Content.ReadFromJsonAsync<ArrivalBagSearchResultDto>(_json, Ct))!.Status);
        Assert.Equal(TrackingEventType.UnloadedFromAircraft, Assert.Single(await ScansAsync(seed)).EventType);
        Assert.Single(await ReceiptsAsync(seed));
    }

    [Fact(DisplayName = "Requests sent at the same time with one scan id load the bag once")]
    public async Task Concurrent_repeats()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var request = new LoadBagRequest("HHT1", seed.Flight, Guid.NewGuid());

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => PostAsync(client, $"/api/departure/bags/{seed.Bag}/load", request)));

        Assert.All(results, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Single(await ScansAsync(seed));
        Assert.Single(await ReceiptsAsync(seed));
    }

    [Fact(DisplayName = "An app that sends no scan id is served as before: a second load is refused and no receipt is kept")]
    public async Task Without_scan_id()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var url = $"/api/departure/bags/{seed.Bag}/load";
        // The body an old app sends.
        var request = new { deviceId = "HHT1", flightId = seed.Flight };

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, url, request));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(client, url, request));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(client, url, new LoadBagRequest("HHT1", seed.Flight, Guid.Empty)));

        Assert.Single(await ScansAsync(seed));
        Assert.Empty(await ReceiptsAsync(seed));
    }

    [Fact(DisplayName = "Two devices using the same id are two actions; a caller without a device claim is told apart by the body")]
    public async Task Two_devices_same_id()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var first = Handheld(app, "HHT1");
        using var second = Handheld(app, "HHT2");
        using var person = Handheld(app, device: null);
        var bag = $"/api/departure/bags/{seed.Bag}";
        var id = Guid.NewGuid();

        await OkBagAsync(first, bag + "/load", new LoadBagRequest("HHT1", seed.Flight, id));
        await OkBagAsync(second, bag + "/unload", new UnloadBagRequest("HHT2", seed.Flight, id));
        await OkBagAsync(person, bag + "/load", new LoadBagRequest(" hht3 ", seed.Flight, id));
        await OkBagAsync(person, bag + "/unload", new UnloadBagRequest(null, seed.Flight, id));

        Assert.Equal(4, (await ScansAsync(seed)).Count);
        Assert.Equal(["device:HHT1", "device:HHT2", "device:HHT3", "user:agent"], (await ReceiptsAsync(seed)).Select(r => r.Source));
    }

    [Fact(DisplayName = "A scan id used for another operation or bag is refused and changes nothing")]
    public async Task Id_used_elsewhere()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var id = Guid.NewGuid();
        await OkBagAsync(client, $"/api/departure/bags/{seed.Bag}/load", new LoadBagRequest("HHT1", seed.Flight, id));

        Assert.Equal(HttpStatusCode.Conflict,
            await PostAsync(client, $"/api/departure/bags/{seed.Bag}/unload", new UnloadBagRequest("HHT1", seed.Flight, id)));
        Assert.Equal(HttpStatusCode.Conflict,
            await PostAsync(client, $"/api/arrival/bags/{seed.ArrivalBag}/unload", new UnloadBagRequest("HHT1", seed.ArrivalFlight, id)));

        Assert.Equal(DepartureBaggageStatus.Loaded, await StatusAsync(seed));
        Assert.Single(await ScansAsync(seed));
        Assert.Single(await ReceiptsAsync(seed));
    }

    [Fact(DisplayName = "A refused request keeps no receipt, so the same id is judged again")]
    public async Task Refused_then_retried()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var bag = $"/api/departure/bags/{seed.Bag}";
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(client, bag + "/force-load",
            new ForceLoadBagRequest("late", "HHT1", seed.Flight + 1, id)));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(client, bag + "/force-load",
            new ForceLoadBagRequest("NOPE", "HHT1", seed.Flight, id)));
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(client, "/api/departure/bags/999999/load",
            new LoadBagRequest("HHT1", seed.Flight, id)));
        Assert.Empty(await ReceiptsAsync(seed));
        Assert.Empty(await ScansAsync(seed));

        await OkBagAsync(client, bag + "/force-load", new ForceLoadBagRequest("late", "HHT1", seed.Flight, id));
        Assert.Single(await ScansAsync(seed));
        Assert.Single(await ReceiptsAsync(seed));
    }

    // The first insert of a tracking event raises the error; a sequence is not rolled back, so later ones pass.
    private static async Task FailFirstEventAsync(Seed seed, string sqlState)
    {
        await using var db = ScannerPostgresFixture.CreateContext(seed.Cs);
        var sql = """
            CREATE SEQUENCE ops.failure;
            CREATE FUNCTION ops.fail_once() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF nextval('ops.failure') = 1 THEN RAISE EXCEPTION 'test failure' USING ERRCODE = 'STATE'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER fail_once BEFORE INSERT ON ops."BagTrackingEvents" FOR EACH ROW EXECUTE FUNCTION ops.fail_once();
            """;
        await db.Database.ExecuteSqlRawAsync(sql.Replace("STATE", sqlState), Ct);
    }

    [Fact(DisplayName = "A failed request keeps nothing, and the retry with the same id applies it")]
    public async Task Failed_then_retried()
    {
        var seed = await SeedAsync();
        await FailFirstEventAsync(seed, "P0001");
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);
        var url = $"/api/departure/bags/{seed.Bag}/load";
        var request = new LoadBagRequest("HHT1", seed.Flight, Guid.NewGuid());

        // The test host has no exception middleware: the failure is a 500.
        Assert.Equal(HttpStatusCode.InternalServerError, await PostAsync(client, url, request));
        Assert.Equal(DepartureBaggageStatus.Waiting, await StatusAsync(seed));
        Assert.Empty(await ReceiptsAsync(seed));

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, url, request));
        Assert.Single(await ScansAsync(seed));
        Assert.Single(await ReceiptsAsync(seed));
    }

    [Fact(DisplayName = "A transient database error inside the transaction is retried and applied once")]
    public async Task Transient_error()
    {
        var seed = await SeedAsync();
        await FailFirstEventAsync(seed, "40001");
        await using var app = await StartAsync(seed);
        using var client = Handheld(app);

        var bag = await OkBagAsync(client, $"/api/departure/bags/{seed.Bag}/load", new LoadBagRequest("HHT1", seed.Flight, Guid.NewGuid()));

        Assert.Equal(DepartureBaggageStatus.Loaded, bag.Status);
        Assert.Equal(DepartureBaggageStatus.Loaded, await StatusAsync(seed));
        Assert.Single(await ScansAsync(seed));
        Assert.Single(await ReceiptsAsync(seed));
    }
}
