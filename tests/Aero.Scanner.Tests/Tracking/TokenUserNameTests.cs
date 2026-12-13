using System.Net;
using System.Net.Http.Headers;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using CompanyType = Aero.Scanner.Domain.Enums.CompanyType;
using SystemDefinedRoles = Aero.Scanner.Contracts.Consts.SystemDefinedRoles;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>Who did it, taken from a token the Scanner issues and reads back (PostgreSQL, Docker).</summary>
// Alone: the endpoints save through the audit interceptor, see ScannerInboxCollection.
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public class TokenUserNameTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private const string _arrivalTag = "0220999999";
    private const string _deviceKey = "a-device-key-for-this-test-only";
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateTime _received = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Seed(string Cs, int Flight, long Bag, long ArrivalBag);

    [Fact(DisplayName = "A load by a handheld is recorded with the handheld's user name")]
    public async Task Handheld()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = TrackingApiHost.Client(app, role: null);
        var hasher = app.Services.GetRequiredService<IPasswordHasherService>();
        await using (var db = ScannerPostgresFixture.CreateContext(seed.Cs))
        {
            var terminal = HandheldTerminal.Create("HHT1", "Ramp 1", null, null);
            terminal.AssignToCompany("CLB");
            db.HandheldTerminalSet.Add(terminal);
            db.SystemConfigurationSet.Add(SystemConfiguration.Create(ScannerSettingKeys.DeviceKey, hasher.Hash(_deviceKey)));
            await db.SaveChangesAsync(Ct);
        }

        using var issued = await client.PostAsJsonAsync("/api/auth/device-token", new DeviceTokenRequest("HHT1", _deviceKey), Ct);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        Authorize(client, (await issued.Content.ReadFromJsonAsync<DeviceTokenResponse>(Ct))!.Token);

        await PostAsync(client, $"/api/departure/bags/{seed.Bag}/load", new LoadBagRequest("HHT1", seed.Flight, Guid.NewGuid()));
        await PostAsync(client, $"/api/arrival/bags/{seed.ArrivalBag}/unload", new UnloadBagRequest("HHT1", null, Guid.NewGuid()));

        var events = await ScansAsync(seed);
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal("HHT1", e.UserName));
    }

    [Fact(DisplayName = "A person without a handheld is recorded by name, on the events and on the scan receipt")]
    public async Task Person()
    {
        var seed = await SeedAsync();
        await using var app = await StartAsync(seed);
        using var client = TrackingApiHost.Client(app, role: null);
        var user = User.Create("jdoe", passwordHash: string.Empty);
        user.AssignRole(SystemDefinedRoles.BaggageAgent);
        var jwt = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var (token, _) = app.Services.GetRequiredService<IJwtTokenService>().GenerateToken(new JwtOptions
        {
            Key = jwt.Key,
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            User = user,
            TenantId = "AYT",
            ExtraClaims = new Dictionary<string, string>
            {
                [ScannerClaimTypes.CompanyType] = nameof(CompanyType.HandlingAgent),
                [ScannerClaimTypes.CompanyCode] = "CLB",
            },
        });
        Authorize(client, token);

        await PostAsync(client, $"/api/departure/bags/{seed.Bag}/load", new LoadBagRequest(null, seed.Flight, Guid.NewGuid()));
        await PostAsync(client, $"/api/departure/bags/{seed.Bag}/unload", new UnloadBagRequest(null, seed.Flight));

        var events = await ScansAsync(seed);
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal("jdoe", e.UserName));
        await using var db = ScannerPostgresFixture.CreateContext(seed.Cs);
        Assert.Equal("user:jdoe", await db.InboxMessageSet.Select(m => m.Source).SingleAsync(Ct));
        Assert.Equal("jdoe", await db.DepartureBagSet.Select(b => b.UserName).SingleAsync(Ct));
    }

    private static Task<WebApplication> StartAsync(Seed seed) => TrackingApiHost.StartWithTokensAsync(seed.Cs, app =>
    {
        app.MapDeviceTokenEndpoints();
        app.MapDepartureBagEndpoints();
        app.MapArrivalBagEndpoints();
    });

    private static void Authorize(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task PostAsync(HttpClient client, string url, object request)
    {
        using var response = await client.PostAsJsonAsync(url, request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The events of the scans, without those of the messages that brought the bags.
    private static async Task<List<BagTrackingEvent>> ScansAsync(Seed seed)
    {
        await using var db = ScannerPostgresFixture.CreateContext(seed.Cs);
        return await db.BagTrackingEventSet.AsNoTracking().Where(e => e.Source == TrackingSource.Scan).ToListAsync(Ct);
    }

    // A departure and an arrival flight handled by CLB, with one bag each.
    private async Task<Seed> SeedAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        int flight;
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
            var departure = DepartureFlight.Create("D1", "TK", "400", "JFK", "JFK", _received.AddHours(6), _day, null);
            departure.SetHandlingCompany("CLB");
            db.DepartureFlightSet.Add(departure);
            var arrival = ArrivalFlight.Create("A1", "LH", "100", "FRA", "FRA", _received.AddHours(1), _day, null);
            arrival.SetHandlingCompany("CLB");
            db.ArrivalFlightSet.Add(arrival);
            await db.SaveChangesAsync(Ct);
            flight = departure.Id;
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
        return new(cs, flight,
            await read.DepartureBagSet.Select(b => b.Id).SingleAsync(Ct),
            await read.ArrivalBagSet.Select(b => b.Id).SingleAsync(Ct));
    }
}
