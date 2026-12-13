using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Tests.Tracking;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.Json;

namespace Aero.Scanner.Tests.Inbox;

/// <summary>The inbox endpoints with the real policies, validators and tenant middleware (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class InboxEndpointTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _passenger = "DOE/JOHN";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // One row of every status, a second message of the key of the dead one, and two handheld receipts.
    private sealed record Rows(long Pending, long Waiting, long Processed, long Skipped, long Dead, long Expired, long Later,
        long Receipt, long DeadReceipt)
    {
        public long[] Untouchable => [Pending, Waiting, Processed, Skipped, Later];
    }

    private static async Task<Rows> SeedAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var inbox = ScannerPostgresFixture.Inbox(db);
        var now = DateTimeOffset.UtcNow;

        async Task<long> AddAsync(string key, Action<InboxMessage>? state = null, string type = MessageTypes.DepartureBaggage,
            string source = "parser", bool receipt = false)
        {
            var envelope = new MessageEnvelope(Guid.NewGuid(), type, 1, "AYT", now, key, null, null, false,
                JsonSerializer.SerializeToElement(new { passenger = _passenger }));
            if (receipt)
                await inbox.AcceptProcessedAsync(source, envelope, Ct);
            else
                await inbox.AcceptAsync(source, envelope, Ct);
            var id = await db.InboxMessageSet.Where(m => m.MessageId == envelope.MessageId).Select(m => m.Id).SingleAsync(Ct);
            if (state is not null)
            {
                var row = (await inbox.FindAsync(id, Ct))!;
                state(row);
                await inbox.SaveStateAsync(row, Ct);
            }
            return id;
        }

        // The error as an earlier build stored it, with the exception message.
        var dead = await AddAsync("departure:TK400:2026-11-12", m => m.MarkDead($"InvalidOperationException: no seat for {_passenger}", now));
        var later = await AddAsync("departure:TK400:2026-11-12", m => m.MarkProcessed(now));
        return new Rows(
            await AddAsync("departure:TK1:2026-11-12"),
            await AddAsync("departure:TK2:2026-11-12", m => m.MarkWaiting("flight:departure:TK2", true, now.AddMinutes(5))),
            await AddAsync("departure:TK3:2026-11-12", m => m.MarkProcessed(now)),
            await AddAsync("departure:TK4:2026-11-12", m => m.MarkSkipped(now)),
            dead,
            await AddAsync("departure:TK5:2026-11-12", m => m.MarkExpired(now), source: "aodb"),
            later,
            await AddAsync("departure:1", type: MessageTypes.ScanLoad, source: "device:HHT1", receipt: true),
            // Nothing makes a receipt dead; if something did, it still could not be requeued here.
            await AddAsync("departure:2", m => m.MarkDead("x", now), type: MessageTypes.ScanUnload, source: "user:agent", receipt: true));
    }

    private static Task<WebApplication> StartAsync(params (string Tenant, string Cs)[] tenants) =>
        TrackingApiHost.StartTenantsAsync(tenants.ToDictionary(t => t.Tenant, t => t.Cs), app => app.MapInboxEndpoints());

    private static HttpClient Admin(WebApplication app, string tenant = "AYT") =>
        TrackingApiHost.Client(app, SystemDefinedRoles.Admin, tenant: tenant);

    private static Task<List<InboxMessage>> StoredAsync(string cs) => QueryAsync(cs, db =>
        db.InboxMessageSet.AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct));

    private static async Task<T> QueryAsync<T>(string cs, Func<Infrastructure.AeroScanDataContext, Task<T>> query)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await query(db);
    }

    private static async Task<List<InboxMessageDto>> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<List<InboxMessageDto>>("/api/inbox/messages?" + query, Ct))!;

    private static async Task<Dictionary<string, int>> CountsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<InboxSummaryDto>("/api/inbox/summary", Ct))!.Statuses.ToDictionary(s => s.Status, s => s.Count);

    [Fact(DisplayName = "Only an administrator of a tenant reaches the inbox")]
    public async Task Authorization()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var rows = await SeedAsync(cs);
        await using var app = await StartAsync(("AYT", cs));
        using var anonymous = TrackingApiHost.Client(app, null, tenant: "AYT");
        using var ramp = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "CLB", tenant: "AYT");
        using var agent = TrackingApiHost.Client(app, SystemDefinedRoles.BaggageAgent, "CLB", tenant: "AYT");
        using var nowhere = Admin(app, "XXX");

        foreach (var (client, expected) in new[] { (anonymous, HttpStatusCode.Unauthorized), (ramp, HttpStatusCode.Forbidden), (agent, HttpStatusCode.Forbidden), (nowhere, HttpStatusCode.NotFound) })
        {
            Assert.Equal(expected, (await client.GetAsync("/api/inbox/summary", Ct)).StatusCode);
            Assert.Equal(expected, (await client.GetAsync("/api/inbox/messages?status=Dead", Ct)).StatusCode);
            Assert.Equal(expected, (await client.PostAsync($"/api/inbox/messages/{rows.Dead}/requeue", null, Ct)).StatusCode);
            Assert.Equal(expected, (await client.PostAsJsonAsync("/api/inbox/requeue", new RequeueInboxMessagesRequest([rows.Dead]), Ct)).StatusCode);
        }
        Assert.Equal(InboxStatus.Dead, (await StoredAsync(cs)).Single(m => m.Id == rows.Dead).Status);
    }

    [Fact(DisplayName = "Counts and lists show states and safe errors, no payload, no message text and no handheld receipt")]
    public async Task Counts_and_lists()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var rows = await SeedAsync(cs);
        await using var app = await StartAsync(("AYT", cs));
        using var admin = Admin(app);

        var summary = (await admin.GetFromJsonAsync<InboxSummaryDto>("/api/inbox/summary", Ct))!.Statuses;
        Assert.Equal([("Pending", 1), ("Waiting", 1), ("Processed", 2), ("Skipped", 1), ("Dead", 1), ("Expired", 1)],
            summary.Select(s => (s.Status, s.Count)));
        Assert.All(summary, s => Assert.InRange(s.OldestAgeSeconds!.Value, 0, 600));

        var body = "";
        foreach (var status in Enum.GetNames<InboxStatus>())
            body += await admin.GetStringAsync("/api/inbox/messages?status=" + status, Ct);
        Assert.DoesNotContain(_passenger, body);
        Assert.DoesNotContain("payload", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("scan.", body);
        Assert.DoesNotContain("device:", body);

        var dead = Assert.Single(await ListAsync(admin, "status=dead"));
        Assert.Equal((rows.Dead, "InvalidOperationException", true), (dead.Id, dead.Error, dead.LaterMessagesApplied));
        var waiting = Assert.Single(await ListAsync(admin, "status=Waiting"));
        Assert.Equal(("flight:departure:TK2", true, false), (waiting.WaitingFor, waiting.BlocksKey, waiting.LaterMessagesApplied));

        Assert.Equal([rows.Later, rows.Processed], (await ListAsync(admin, "status=Processed")).Select(m => m.Id));
        Assert.Equal(rows.Later, Assert.Single(await ListAsync(admin, "status=Processed&limit=1")).Id);
        Assert.Equal(rows.Processed, Assert.Single(await ListAsync(admin, $"status=Processed&afterId={rows.Later}")).Id);
        Assert.Equal(rows.Expired, Assert.Single(await ListAsync(admin, $"status=Expired&source=aodb&type={MessageTypes.DepartureBaggage}")).Id);
        Assert.Empty(await ListAsync(admin, "status=Expired&source=parser"));

        foreach (var query in new[] { "", "?status=4", "?status=Lost" })
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/inbox/messages" + query, Ct)).StatusCode);
    }

    [Fact(DisplayName = "A dead or expired message is requeued; any other one, and a handheld receipt, stays as it is")]
    public async Task Requeue()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var rows = await SeedAsync(cs);
        await using var app = await StartAsync(("AYT", cs));
        using var admin = Admin(app);
        var before = await StoredAsync(cs);
        Task<HttpResponseMessage> One(long id) => admin.PostAsync($"/api/inbox/messages/{id}/requeue?confirm=true", null, Ct);
        Task<HttpResponseMessage> Many(params long[] ids) => admin.PostAsJsonAsync("/api/inbox/requeue", new RequeueInboxMessagesRequest(ids, true), Ct);

        foreach (var id in rows.Untouchable)
            Assert.Equal(HttpStatusCode.Conflict, (await One(id)).StatusCode);
        foreach (var id in new[] { rows.Receipt, rows.DeadReceipt, 999_999 })
            Assert.Equal(HttpStatusCode.NotFound, (await One(id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Many()).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Many([.. Enumerable.Range(1, 501).Select(i => (long)i)])).StatusCode);
        Assert.Equal(before.Select(State), (await StoredAsync(cs)).Select(State));

        Assert.Equal(HttpStatusCode.OK, (await One(rows.Dead)).StatusCode);
        var many = await Many([rows.Expired, rows.Dead, rows.Receipt, rows.DeadReceipt, .. rows.Untouchable, 999_999, rows.Expired]);
        var result = (await many.Content.ReadFromJsonAsync<InboxRequeueResultDto>(Ct))!;
        Assert.Equal([rows.Expired], result.Requeued);
        Assert.Equal(new[] { rows.Dead, rows.Receipt, rows.DeadReceipt, 999_999 }.Concat(rows.Untouchable).Order(), result.NotRequeued);

        var after = await StoredAsync(cs);
        foreach (var id in new[] { rows.Dead, rows.Expired })
        {
            var row = after.Single(m => m.Id == id);
            Assert.Equal((InboxStatus.Pending, 0, null, null), (row.Status, row.Attempts, row.ProcessedAtUtc, row.NextAttemptAtUtc));
        }
        Assert.Equal(before.Where(m => m.Id != rows.Dead && m.Id != rows.Expired).Select(State),
            after.Where(m => m.Id != rows.Dead && m.Id != rows.Expired).Select(State));

        static (long, InboxStatus, int) State(InboxMessage m) => (m.Id, m.Status, m.Attempts);
    }

    // A dead or expired message as the pump stores it, with a passenger in its data.
    private static async Task<long> AddFailedAsync(string cs, string type, string? messageType, InboxStatus status = InboxStatus.Dead)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var inbox = ScannerPostgresFixture.Inbox(db);
        var now = DateTimeOffset.UtcNow;
        var envelope = new MessageEnvelope(Guid.NewGuid(), type, 1, "AYT", now, "departure:TK400:2026-11-12", null, null, false,
            JsonSerializer.SerializeToElement(new { messageType, passenger = _passenger }));
        await inbox.AcceptAsync("parser", envelope, Ct);
        var row = (await inbox.FindAsync(await db.InboxMessageSet.Where(m => m.MessageId == envelope.MessageId).Select(m => m.Id).SingleAsync(Ct), Ct))!;
        if (status == InboxStatus.Dead)
            row.MarkDead("InvalidOperationException", now);
        else
            row.MarkExpired(now);
        await inbox.SaveStateAsync(row, Ct);
        return row.Id;
    }

    [Theory(DisplayName = "A message that changes bags, and a flight update, is requeued only when the request confirms it")]
    [InlineData(MessageTypes.DepartureBaggage, "BSM", "BSM")]
    [InlineData(MessageTypes.DepartureBaggage, "BSMCHG", "BSMCHG")]
    [InlineData(MessageTypes.DepartureBaggage, "BSMDEL", "BSMDEL")]
    [InlineData(MessageTypes.DepartureBaggage, "BUM", "BUM")]
    [InlineData(MessageTypes.ArrivalBaggage, "BSM", "BSM")]
    [InlineData(MessageTypes.ArrivalBaggage, "BSMCHG", "BSMCHG")]
    [InlineData(MessageTypes.ArrivalBaggage, "BSMDEL", "BSMDEL")]
    // A type nobody knows is not taken to be harmless, and is not repeated to the caller.
    [InlineData(MessageTypes.DepartureBaggage, _passenger, null)]
    [InlineData(MessageTypes.DepartureBaggage, null, null)]
    [InlineData(MessageTypes.FlightUpdated, null, null)]
    [InlineData(MessageTypes.FlightDeleted, null, null)]
    public async Task Risky_messages_need_confirmation(string type, string? messageType, string? shown)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var dead = await AddFailedAsync(cs, type, messageType);
        var expired = await AddFailedAsync(cs, type, messageType, InboxStatus.Expired);
        await using var app = await StartAsync(("AYT", cs));
        using var admin = Admin(app);

        foreach (var response in new[]
        {
            await admin.PostAsync($"/api/inbox/messages/{dead}/requeue", null, Ct),
            await admin.PostAsync($"/api/inbox/messages/{dead}/requeue?confirm=false", null, Ct),
            await admin.PostAsJsonAsync("/api/inbox/requeue", new { ids = new[] { dead, expired } }, Ct)
        })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(_passenger, body);
            var refusal = JsonSerializer.Deserialize<InboxConfirmationRequiredDto>(body, JsonSerializerOptions.Web)!;
            Assert.Contains("confirm", refusal.Message);
            var flight = type is MessageTypes.FlightUpdated or MessageTypes.FlightDeleted;
            Assert.Equal(flight, refusal.Message.Contains("overwrite newer flight data, and can wake waiting bag messages", StringComparison.Ordinal));
            Assert.Equal(!flight, refusal.Message.Contains("handheld", StringComparison.Ordinal));
            Assert.All(refusal.NeedsConfirmation, m => Assert.Equal((type, shown), (m.Type, m.MessageType)));
            Assert.Contains(dead, refusal.NeedsConfirmation.Select(m => m.Id));
        }
        Assert.Equal([InboxStatus.Dead, InboxStatus.Expired], (await StoredAsync(cs)).Select(m => m.Status));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/inbox/messages/{dead}/requeue?confirm=true", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/inbox/requeue", new { ids = new[] { expired }, confirm = true }, Ct)).StatusCode);
        Assert.All(await StoredAsync(cs), m => Assert.Equal(InboxStatus.Pending, m.Status));
    }

    [Theory(DisplayName = "A message that changes no bag and no flight data is requeued without confirmation")]
    [InlineData(MessageTypes.DepartureBaggage, "BPM")]
    [InlineData(MessageTypes.DepartureBaggage, "BCMFOM")]
    [InlineData(MessageTypes.DepartureBaggage, "BCMFCM")]
    [InlineData(MessageTypes.DepartureBaggage, "BCMDBM")]
    [InlineData(MessageTypes.ArrivalBaggage, "BPM")]
    [InlineData(MessageTypes.FlightState, "FOM")]
    [InlineData(MessageTypes.FlightState, "FCM")]
    // What the BRS could not read as a flight update: no handler takes it.
    [InlineData("flight.unreadable", null)]
    public async Task Other_messages_need_no_confirmation(string type, string? messageType)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var one = await AddFailedAsync(cs, type, messageType);
        var other = await AddFailedAsync(cs, type, messageType, InboxStatus.Expired);
        await using var app = await StartAsync(("AYT", cs));
        using var admin = Admin(app);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/inbox/messages/{one}/requeue", null, Ct)).StatusCode);
        var many = await admin.PostAsJsonAsync("/api/inbox/requeue", new { ids = new[] { other } }, Ct);

        Assert.Equal([other], (await many.Content.ReadFromJsonAsync<InboxRequeueResultDto>(Ct))!.Requeued);
        Assert.All(await StoredAsync(cs), m => Assert.Equal(InboxStatus.Pending, m.Status));
    }

    [Fact(DisplayName = "A bulk call without confirmation requeues nothing when one of its messages needs it")]
    public async Task Mixed_bulk_is_all_or_nothing()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var fom = await AddFailedAsync(cs, MessageTypes.FlightState, "FOM");
        var update = await AddFailedAsync(cs, MessageTypes.FlightUpdated, null);
        var bum = await AddFailedAsync(cs, MessageTypes.DepartureBaggage, "BUM");
        var bpm = await AddFailedAsync(cs, MessageTypes.DepartureBaggage, "BPM");
        await using var app = await StartAsync(("AYT", cs));
        using var admin = Admin(app);

        var response = await admin.PostAsJsonAsync("/api/inbox/requeue", new RequeueInboxMessagesRequest([fom, update, bum, bpm, 999]), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var refusal = (await response.Content.ReadFromJsonAsync<InboxConfirmationRequiredDto>(Ct))!;
        Assert.Equal(
            [new InboxUnconfirmedDto(update, MessageTypes.FlightUpdated, null, false), new InboxUnconfirmedDto(bum, MessageTypes.DepartureBaggage, "BUM", false)],
            refusal.NeedsConfirmation);
        // Both reasons.
        Assert.Contains("overwrite newer flight data", refusal.Message);
        Assert.Contains("handheld", refusal.Message);
        Assert.All(await StoredAsync(cs), m => Assert.Equal(InboxStatus.Dead, m.Status));
    }

    [Fact(DisplayName = "An administrator sees and requeues only the inbox of the own tenant")]
    public async Task Tenants_are_apart()
    {
        var ayt = await postgres.CreateMigratedDatabaseAsync();
        var saw = await postgres.CreateMigratedDatabaseAsync();
        var rows = await SeedAsync(ayt);
        // The same ids in the other database.
        Assert.Equal(rows, await SeedAsync(saw));
        await using var app = await StartAsync(("AYT", ayt), ("SAW", saw));
        using var first = Admin(app, "AYT");
        using var second = Admin(app, "SAW");

        Assert.Equal(HttpStatusCode.OK, (await first.PostAsync($"/api/inbox/messages/{rows.Dead}/requeue?confirm=true", null, Ct)).StatusCode);

        Assert.Equal((0, 2), ((await CountsAsync(first))["Dead"], (await CountsAsync(first))["Pending"]));
        Assert.Equal((1, 1), ((await CountsAsync(second))["Dead"], (await CountsAsync(second))["Pending"]));
        Assert.Equal(InboxStatus.Dead, (await StoredAsync(saw)).Single(m => m.Id == rows.Dead).Status);
    }
}
