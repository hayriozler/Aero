using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Audits;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Tests.Tracking;
using Aero.Shared.Contracts.Dtos;
using Aero.Shared.Domain.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Tests;

/// <summary>Who may read which change history, and what it may hold (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Collection(nameof(ScannerInboxTests))]
public class AuditHistoryTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Seeded(int OwnFlight, int OtherFlight, int OwnUser, int OtherUser, int OwnTerminal, int OtherTerminal);

    private static async Task<Seeded> SeedAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AeroScanDataContext>();

        db.CompanySet.AddRange(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent), Company.Create("HVS", "Havas", CompanyType.HandlingAgent));
        await db.SaveChangesAsync(Ct);

        var departure = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        DepartureFlight Flight(string number, string company)
        {
            var flight = DepartureFlight.Create("R" + number, "TK", number, "LHR", "LHR", departure, DateOnly.FromDateTime(departure), null);
            flight.SetCountryType("D");
            flight.SetHandlingCompany(company);
            return flight;
        }
        var (ownFlight, otherFlight) = (Flight("100", "CLB"), Flight("200", "HVS"));
        db.DepartureFlightSet.AddRange(ownFlight, otherFlight);

        var (ownUser, otherUser) = (User.Create("own", "hash", "Own"), User.Create("other", "hash", "Other"));
        db.UserSet.AddRange(ownUser, otherUser);

        var (ownTerminal, otherTerminal) = (HandheldTerminal.Create("HHT-1", "One", null, null), HandheldTerminal.Create("HHT-2", "Two", null, null));
        ownTerminal.AssignToCompany("CLB");
        otherTerminal.AssignToCompany("HVS");
        db.HandheldTerminalSet.AddRange(ownTerminal, otherTerminal);
        await db.SaveChangesAsync(Ct);

        db.UserProfileSet.AddRange(ScannerUserProfile.Create(ownUser.Id, "CLB", "Own"), ScannerUserProfile.Create(otherUser.Id, "HVS", "Other"));
        await db.SaveChangesAsync(Ct);

        return new(ownFlight.Id, otherFlight.Id, ownUser.Id, otherUser.Id, ownTerminal.Id, otherTerminal.Id);
    }

    private static string History(string type, string pk) => $"/api/audits/{type}?pk={Uri.EscapeDataString(pk)}";

    private static string Id(int id) => JsonSerializer.Serialize(new { Id = id });

    private static async Task<int> EntryCountAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<AuditEntryDto>>(Ct))!.Count;
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string url) => (await client.GetAsync(url, Ct)).StatusCode;

    [Fact(DisplayName = "Each role reads the history of the pages it can open; any other type is not found")]
    public async Task Types_have_the_policy_of_their_page()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, app => app.MapScannerAuditEndpoints());
        var ids = await SeedAsync(app);
        using var admin = TrackingApiHost.Client(app, SystemDefinedRoles.Admin);
        using var ramp = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "CLB");
        using var agent = TrackingApiHost.Client(app, SystemDefinedRoles.BaggageAgent, "CLB");
        using var anonymous = TrackingApiHost.Client(app, null);

        var company = History("Company", JsonSerializer.Serialize(new { Code = "CLB" }));
        Assert.Equal(1, await EntryCountAsync(admin, company));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(ramp, company));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(agent, company));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(anonymous, company));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(ramp, History("AirlineHandlingContract", Id(1))));

        foreach (var url in new[] { History("User", Id(ids.OwnUser)), History("HandheldTerminal", Id(ids.OwnTerminal)) })
        {
            Assert.Equal(1, await EntryCountAsync(ramp, url));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(agent, url));
        }

        // Flights and the mapping tables: every signed-in role.
        Assert.Equal(1, await EntryCountAsync(agent, History("DepartureFlight", Id(ids.OwnFlight))));
        foreach (var type in new[] { "AirlineClassMap", "ArrivalDayOffset", "ContainerType", "ContainerTypeClass", "FlightStatusMap", "ResourceStatusMap" })
            Assert.Equal(0, await EntryCountAsync(agent, History(type, Id(999))));

        // Nothing else is served, to the administrator neither.
        foreach (var type in new[] { "SystemConfiguration", "Role", "UserRole", "AeroConfiguration", "Container", "TrackingPoint",
                     "AirlineHandlingContractFlightNumber", "Nothing" })
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(admin, History(type, Id(1))));
    }

    [Fact(DisplayName = "Without the administrator role only the own company's records have a history; a deleted record has none")]
    public async Task History_follows_the_company()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, app => app.MapScannerAuditEndpoints());
        var ids = await SeedAsync(app);
        using var admin = TrackingApiHost.Client(app, SystemDefinedRoles.Admin);
        using var ramp = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "CLB");

        foreach (var (type, other) in new[] { ("DepartureFlight", ids.OtherFlight), ("User", ids.OtherUser), ("HandheldTerminal", ids.OtherTerminal) })
        {
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(ramp, History(type, Id(other))));
            Assert.Equal(1, await EntryCountAsync(admin, History(type, Id(other))));
        }
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(ramp, History("User", "1")));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AeroScanDataContext>();
            db.HandheldTerminalSet.Remove(await db.HandheldTerminalSet.SingleAsync(h => h.Id == ids.OwnTerminal, Ct));
            await db.SaveChangesAsync(Ct);
        }
        var deleted = History("HandheldTerminal", Id(ids.OwnTerminal));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(ramp, deleted));
        Assert.Equal(2, await EntryCountAsync(admin, deleted));
    }

    [Fact(DisplayName = "The history of a secret setting holds no value, the history of another setting does")]
    public async Task Secret_values_are_not_recorded()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, app => app.MapSystemConfigurationEndpoints());
        using var admin = TrackingApiHost.Client(app, SystemDefinedRoles.Admin);
        const string configs = "/api/system-configs";

        // Keys are compared without case.
        foreach (var key in new[] { ScannerSettingKeys.DeviceKey, "EXITPASSWORD", "Ordinary" })
        {
            Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync(configs, new CreateSystemConfigurationRequest(key, "first-value", null), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{configs}/{key}", new UpdateSystemConfigurationRequest("second-value", "changed"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{configs}/{key}", Ct)).StatusCode);
        }

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var rows = await db.SystemConfigurationLogSet.AsNoTracking().OrderBy(l => l.Id).ToListAsync(Ct);
        Assert.Equal(9, rows.Count);

        foreach (var row in rows.Take(6))
        {
            using var snapshot = JsonDocument.Parse(row.Snapshot);
            var value = snapshot.RootElement.GetProperty("Value");
            if (row.Action == "Modified")
                Assert.Equal(("***", "***"), (value.GetProperty("old").GetString(), value.GetProperty("new").GetString()));
            else
                Assert.Equal("***", value.GetString());
        }
        Assert.All(rows.Skip(6), row => Assert.Contains("-value", row.Snapshot));
    }

    [Fact(DisplayName = "The migration blanks the secret values the history already holds and nothing else")]
    public async Task Recorded_secret_values_are_removed()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261212192900_Tracking", Ct);

        SystemConfigurationLog Row(string key, string action, string snapshot) => new()
        {
            PrimaryKey = JsonSerializer.Serialize(new { Key = key }),
            Action = action,
            Snapshot = snapshot,
            Timestamp = DateTime.UtcNow,
            CreatedBy = "admin",
        };
        db.SystemConfigurationLogSet.AddRange(
            Row("DeviceKey", "Added", """{"Name":"DeviceKey","Value":"hash-1","Description":"key"}"""),
            Row("exitpassword", "Modified", """{"Value":{"old":"hash-2","new":"hash-3"},"Description":{"old":"a","new":"b"}}"""),
            Row("ExitPassword", "Deleted", """{"Name":"ExitPassword","Value":"hash-4"}"""),
            Row("ExitPassword", "Modified", """{"Description":{"old":"c","new":"d"}}"""),
            Row("Ordinary", "Added", """{"Name":"Ordinary","Value":"kept"}"""));
        await db.SaveChangesAsync(Ct);

        await migrator.MigrateAsync(cancellationToken: Ct);

        var snapshots = await db.SystemConfigurationLogSet.AsNoTracking().OrderBy(l => l.Id).Select(l => l.Snapshot).ToListAsync(Ct);
        Assert.DoesNotContain(snapshots, s => s.Contains("hash-"));
        AssertJson("""{"Name":"DeviceKey","Value":"***","Description":"key"}""", snapshots[0]);
        AssertJson("""{"Value":{"old":"***","new":"***"},"Description":{"old":"a","new":"b"}}""", snapshots[1]);
        AssertJson("""{"Name":"ExitPassword","Value":"***"}""", snapshots[2]);
        AssertJson("""{"Description":{"old":"c","new":"d"}}""", snapshots[3]);
        AssertJson("""{"Name":"Ordinary","Value":"kept"}""", snapshots[4]);

        static void AssertJson(string expected, string actual) =>
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), $"Expected {expected}, got {actual}");
    }
}
