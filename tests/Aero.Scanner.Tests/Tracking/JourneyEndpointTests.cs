using System.Net;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Tests.TextMessageParser;
using Microsoft.AspNetCore.Builder;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>The journey of a bag and the unmapped locations, with the real policies (PostgreSQL, Docker).</summary>
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public class JourneyEndpointTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0117814872";
    private const string _journey = "/api/tracking/bags/" + _tag + "/journey";
    private const string _unmapped = "/api/tracking/unmapped-locations";
    private static readonly DateOnly _day = new(2027, 2, 5);
    private static readonly DateTime _received = new(2027, 2, 5, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Bpm(params string[] body) => string.Join("\n", ["BPM", ".V/1LOSL", .. body, "ENDBPM"]);

    private static async Task ApplyAsync(string cs, ParserChain parser, string raw, DateTime received)
    {
        var (departures, _) = await parser.SendAsync(raw, received);
        foreach (var e in departures)
        {
            await using var db = ScannerPostgresFixture.CreateContext(cs);
            // The parser stamps the row when it is written, which here is today and not the made-up receipt time.
            Assert.Equal(ApplyOutcome.Applied,
                await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(e with { CreatedAtUtc = received }, Ct));
        }
    }

    // SK4416 is handled by CLB, SK999 by HVS. The bag: its BSM, then BPMs that arrive in another order than they were read.
    private async Task<string> DatabaseAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            foreach (var (code, number) in new[] { ("CLB", "4416"), ("HVS", "999") })
            {
                db.CompanySet.Add(Company.Create(code, code, CompanyType.HandlingAgent));
                var flight = DepartureFlight.Create("D" + number, "SK", number, "TOS", "TOS", _received.AddHours(6), _day, null);
                flight.SetHandlingCompany(code);
                db.DepartureFlightSet.Add(flight);
            }
            await db.SaveChangesAsync(Ct);
        }

        await using var parser = new ParserChain();
        var bsm = string.Join("\n", "BSM", ".V/1LAYT", ".F/SK4416/05FEB/TOS", $".N/{_tag}001", ".S/Y/12A/C/001", ".P/SMITHERS/JOHN", "ENDBSM");
        await ApplyAsync(cs, parser, bsm, new DateTime(2027, 2, 5, 7, 0, 0, DateTimeKind.Utc));
        // Loaded at 10:59, received first; screened at 08:00, received later.
        await ApplyAsync(cs, parser, Bpm(".J/S//CI621/05FEB/1059Z/LB9", ".F/SK4416/05FEB/TOS", $".N/{_tag}001"), _received);
        await ApplyAsync(cs, parser, Bpm(".J/S//HBS302/05FEB/0800Z/HBS", ".F/SK4416/05FEB/TOS", $".N/{_tag}001"), _received.AddMinutes(1));
        // A reading on another handler's flight, and one without any flight.
        await ApplyAsync(cs, parser, Bpm(".J/S//CI621/05FEB/1100Z/LB9", ".F/SK999/05FEB/TOS", $".N/{_tag}001"), _received);
        await ApplyAsync(cs, parser, Bpm(".J/S//CI621/05FEB/1101Z/XX1", $".N/{_tag}001"), _received);
        return cs;
    }

    private static Task<WebApplication> StartAsync(string cs) => TrackingApiHost.StartAsync(cs, app => app.MapTrackingEndpoints());

    private static HttpClient Operator(WebApplication app)
    {
        var client = TrackingApiHost.Client(app, SystemDefinedRoles.Admin);
        client.DefaultRequestHeaders.Add(TrackingApiHost.CompanyTypeHeader, nameof(CompanyType.AirportOperator));
        return client;
    }

    [Fact(DisplayName = "The journey is in the order things happened, has no passenger data, and an alias added later places old events")]
    public async Task Order_and_late_alias()
    {
        var cs = await DatabaseAsync();
        await using var app = await StartAsync(cs);
        using var admin = Operator(app);

        var before = (await admin.GetFromJsonAsync<BagJourneyDto>(_journey, Ct))!;
        Assert.Equal(["BsmReceived", "Seen", "Seen", "Seen", "Seen"], before.Events.Select(e => e.EventType));
        Assert.Equal([7, 8, 10, 11, 11], before.Events.Select(e => e.OccurredAtUtc.Hour));
        Assert.Equal((_day.AddDays(-30), null), (before.From, before.To));
        // Without a scan the BSM of a bag checked in here stands for acceptance.
        Assert.Equal(("BsmReceived", "Message"), (before.Summary.Acceptance!.EventType, before.Summary.Acceptance.Basis));
        Assert.Equal((null, null, null), (before.Summary.Load, before.Summary.Transfer, before.Summary.Arrival));
        var locations = (await admin.GetFromJsonAsync<List<UnmappedLocationDto>>(_unmapped, Ct))!;
        Assert.Equal([("LB9", 2), ("HBS", 1), ("XX1", 1)], locations.Select(l => (l.Location, l.Events)));

        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            var aircraft = TrackingPoint.Create("AYT", null, "STAND-9", "Stand 9", TrackingPointType.Aircraft, TrackingStage.Load,
                TrackingDirection.Departure, false, false);
            db.TrackingPointSet.Add(aircraft);
            await db.SaveChangesAsync(Ct);
            db.TrackingPointAliasSet.Add(TrackingPointAlias.Create(aircraft.Id, "lb9"));
            await db.SaveChangesAsync(Ct);
        }

        var after = (await admin.GetFromJsonAsync<BagJourneyDto>(_journey, Ct))!;
        var placed = after.Events[2];
        Assert.Equal(("Seen", "LoadedOnAircraft", "STAND-9"), (placed.EventType, placed.EffectiveEventType, placed.TrackingPoint!.Code));
        Assert.Equal((placed.EventUid, "Tracking", "STAND-9"),
            (after.Summary.Load!.EventUid, after.Summary.Load.Basis, after.Summary.Load.TrackingPointCode));
        Assert.Equal(["HBS", "XX1"], (await admin.GetFromJsonAsync<List<UnmappedLocationDto>>(_unmapped, Ct))!.Select(l => l.Location));

        var json = await admin.GetStringAsync(_journey, Ct);
        Assert.DoesNotContain("SMITHERS", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("JOHN", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passenger", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "A load unit on an arrival BPM is containerised and is no load evidence, also when container scans count as loading")]
    public async Task Arrival_load_unit_is_not_a_load()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            db.ArrivalFlightSet.Add(ArrivalFlight.Create("A1", "LH", "100", "FRA", "FRA", _received.AddHours(-2), _day, null));
            db.SystemConfigurationSet.Add(SystemConfiguration.Create(ScannerSettingKeys.ContainerLoads, "true"));
            await db.SaveChangesAsync(Ct);
        }
        await using var parser = new ParserChain();
        foreach (var unit in new[] { ".U/AKE12345LH/1/M", ".U/AKE12346LH" })
        {
            var (_, arrivals) = await parser.SendAsync(Bpm(".I/LH100/05FEB/FRA", unit, $".N/{_tag}001", ".Q/001"), _received);
            await using var db = ScannerPostgresFixture.CreateContext(cs);
            Assert.Equal(ApplyOutcome.Applied,
                await ScannerPostgresFixture.Applier(db).ApplyArrivalBagEventAsync(Assert.Single(arrivals), Ct));
        }

        await using var app = await StartAsync(cs);
        using var admin = Operator(app);
        var journey = (await admin.GetFromJsonAsync<BagJourneyDto>(_journey, Ct))!;

        Assert.Equal(["Containerised", "Containerised"], journey.Events.Select(e => e.EffectiveEventType));
        Assert.Equal(["1", null], journey.Events.Select(e => e.Compartment));
        Assert.Null(journey.Summary.Load);
    }

    [Fact(DisplayName = "A handling company sees the events of its own flights only; events without a flight are the operator's")]
    public async Task Company_scope()
    {
        var cs = await DatabaseAsync();
        await using var app = await StartAsync(cs);
        using var operatorClient = Operator(app);
        using var clb = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "CLB");
        using var hvs = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "HVS");
        using var other = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "TGS");
        using var agent = TrackingApiHost.Client(app, SystemDefinedRoles.BaggageAgent, "CLB");
        using var anonymous = TrackingApiHost.Client(app, null);

        Assert.Equal(5, (await operatorClient.GetFromJsonAsync<BagJourneyDto>(_journey, Ct))!.Events.Count);
        Assert.Equal(["4416", "4416", "4416"], (await clb.GetFromJsonAsync<BagJourneyDto>(_journey, Ct))!.Events.Select(e => e.FlightNumber));
        Assert.Equal(["999"], (await hvs.GetFromJsonAsync<BagJourneyDto>(_journey, Ct))!.Events.Select(e => e.FlightNumber));
        Assert.Equal(["LB9"], (await hvs.GetFromJsonAsync<List<UnmappedLocationDto>>(_unmapped, Ct))!.Select(l => l.Location));
        // Not found rather than forbidden: the tag's existence is not told.
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(_journey, Ct)).StatusCode);
        Assert.Empty((await other.GetFromJsonAsync<List<UnmappedLocationDto>>(_unmapped, Ct))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync(_journey, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(_unmapped, Ct)).StatusCode);
    }

    [Fact(DisplayName = "The journey is bounded by date and airline; a bad tag or range is refused")]
    public async Task Filters()
    {
        var cs = await DatabaseAsync();
        await using var app = await StartAsync(cs);
        using var admin = Operator(app);

        Assert.Equal(5, (await admin.GetFromJsonAsync<BagJourneyDto>($"{_journey}?from=2027-02-05&to=2027-02-05", Ct))!.Events.Count);
        // The event without a flight has no airline.
        Assert.Equal(4, (await admin.GetFromJsonAsync<BagJourneyDto>($"{_journey}?airline=sk", Ct))!.Events.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{_journey}?airline=LH", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{_journey}?from=2027-02-06", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/tracking/bags/0117000000/journey", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/tracking/bags/ABC/journey", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{_journey}?from=2027-02-06&to=2027-02-05", Ct)).StatusCode);
    }
}
