using System.Net;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>TextMessages.ProcessingStatus (RECEIVED, PARSED, FAILED, DUPLICATE) and ConsumedAt (all events acknowledged).</summary>
[Trait("Kind", "Postgres")]
public class ProcessingStatusTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // What the background service does around the processor: claim, process, mark.
    private static async Task FinishAsync(TextMessageParserDbContext db, long id, bool success)
    {
        await db.TextMessages.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, TextMessageStatus.Processing), Ct);
        db.ChangeTracker.Clear();
        var message = await db.TextMessages.FirstAsync(m => m.Id == id, Ct);
        if (success) message.MarkProcessed(DateTime.UtcNow); else message.MarkFailed(DateTime.UtcNow);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
    }

    private static string Term(params string[] body) => BsmText([".V/1XFRA", .. body]);

    [Fact(DisplayName = "A new message is RECEIVED with no ConsumedAt; MarkProcessed makes it PARSED, MarkFailed makes it FAILED")]
    public async Task Status_follows_the_processing()
    {
        using var db = TestDbContextFactory.Create();
        var ok = await SendAsync(db, BsmText(V, F, N1, P), T0);
        var other = await ReceiveAsync(db, BsmText(V, F, N2, P), T0);
        var fresh = await db.TextMessages.AsNoTracking().SingleAsync(m => m.Id == ok.Id, Ct);
        Check.True(fresh.ProcessingStatus == TextMessageProcessingStatus.Received && fresh.ConsumedAt is null, "Stored, not marked yet: RECEIVED.");

        var message = await db.TextMessages.FirstAsync(m => m.Id == ok.Id, Ct);
        db.Entry(message).Property(nameof(TextMessage.Status)).CurrentValue = TextMessageStatus.Processing;
        message.MarkProcessed(DateTime.UtcNow);
        var failing = await db.TextMessages.FirstAsync(m => m.Id == other.Id, Ct);
        db.Entry(failing).Property(nameof(TextMessage.Status)).CurrentValue = TextMessageStatus.Processing;
        failing.MarkFailed(DateTime.UtcNow);
        await db.SaveChangesAsync(Ct);

        Check.Equal(TextMessageProcessingStatus.Parsed, message.ProcessingStatus, "Processed without errors.");
        Check.Equal(TextMessageProcessingStatus.Failed, failing.ProcessingStatus, "Processed with errors.");
    }

    [Fact(DisplayName = "Postgres: POST /api/textmessages answers RECEIVED for a new text and DUPLICATE for a resend; the stored row keeps its status")]
    public async Task Endpoint_reports_the_status()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();
        var raw = BsmText(V, F, N1, P);

        var first = await client.PostAsJsonAsync("/api/textmessages", new { message = raw }, Ct);
        var firstBody = await first.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(Ct);
        Check.True(first.StatusCode == HttpStatusCode.Accepted && firstBody?.ProcessingStatus == "RECEIVED", "New text: RECEIVED.");

        var again = await client.PostAsJsonAsync("/api/textmessages", new { message = raw }, Ct);
        var againBody = await again.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(Ct);
        Check.True(again.StatusCode == HttpStatusCode.OK && againBody?.ProcessingStatus == "DUPLICATE" && againBody.Id == firstBody?.Id, "Resend: DUPLICATE, same id.");

        await using var db = PostgresFixture.CreateContext(cs);
        var row = await db.TextMessages.SingleAsync(Ct);
        Check.True(row.ProcessingStatus == "RECEIVED" && row.DuplicateCount == 1, "The row keeps RECEIVED and only counts the resend.");
    }

    [Fact(DisplayName = "Postgres: the background service sets PARSED on a parsed message")]
    public async Task Background_service_sets_parsed()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: false, cs);
        using var client = factory.CreateClient();
        var posted = await client.PostAsJsonAsync("/api/textmessages", new { message = BsmText(V, F, N1, P) }, Ct);
        var id = (await posted.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(Ct))!.Id;

        string? status = null;
        for (var i = 0; i < 100 && status is null or "RECEIVED"; i++)
        {
            await using var db = PostgresFixture.CreateContext(cs);
            status = await db.TextMessages.Where(m => m.Id == id).Select(m => m.ProcessingStatus).SingleAsync(Ct);
            if (status == "RECEIVED") await Task.Delay(300, Ct);
        }
        Check.Equal(TextMessageProcessingStatus.Parsed, status, "The service marked the message PARSED.");
    }

    [Fact(DisplayName = "Postgres: ConsumedAt is set only when every event of the message is acknowledged (departure and arrival feeds), once, and a resend never resets it")]
    public async Task Consumed_when_all_events_are_acknowledged()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();
        var departureRaw = BsmText(V, F, N1, N2, P); // several tags: several departure events
        var departureMessage = (await (await client.PostAsJsonAsync("/api/textmessages", new { message = departureRaw }, Ct)).Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(Ct))!.Id;
        long arrivalMessage, flightMessage;
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            Check.True(await ProcessAsync(db, departureMessage), "Departure message processed.");
            arrivalMessage = (await SendAsync(db, Term(".I/LH100/11NOV/JFK/Y", N3, P), T0.AddMinutes(1))).Id;
            flightMessage = (await SendAsync(db, BcmText("FOM", V, F), T0.AddMinutes(2))).Id;
            foreach (var id in new[] { departureMessage, arrivalMessage, flightMessage })
                await FinishAsync(db, id, success: true);
        }

        async Task<DateTime?> ConsumedAtAsync(long id)
        {
            await using var db = PostgresFixture.CreateContext(cs);
            return await db.TextMessages.Where(m => m.Id == id).Select(m => m.ConsumedAt).SingleAsync(Ct);
        }

        var departure = (await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", Ct))!.Where(e => e.TextMessageId == departureMessage).ToList();
        Check.True(departure.Count >= 2, "Several departure events from one message.");

        await client.PostAsJsonAsync("/api/parsedmessages/consumed", new { ids = departure.Take(departure.Count - 1).Select(e => e.Id).ToArray() }, Ct);
        Check.True(await ConsumedAtAsync(departureMessage) is null, "One of two events acknowledged: not consumed yet.");

        await client.PostAsJsonAsync("/api/parsedmessages/consumed", new { ids = new[] { departure[^1].Id } }, Ct);
        var consumedAt = await ConsumedAtAsync(departureMessage);
        Check.True(consumedAt is not null, "Both acknowledged: consumed.");
        Check.True(await ConsumedAtAsync(arrivalMessage) is null && await ConsumedAtAsync(flightMessage) is null, "Other messages are not touched.");

        var arrival = await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>("/api/arrivalbaggageevents", Ct);
        await client.PostAsJsonAsync("/api/arrivalbaggageevents/consumed", new { ids = arrival!.Select(e => e.Id).ToArray() }, Ct);
        Check.True(await ConsumedAtAsync(arrivalMessage) is not null, "The arrival feed counts too.");

        var flights = await client.GetFromJsonAsync<List<FlightEventResponse>>("/api/flightevents", Ct);
        await client.PostAsJsonAsync("/api/flightevents/consumed", new { ids = flights!.Select(e => e.Id).ToArray() }, Ct);
        Check.True(await ConsumedAtAsync(flightMessage) is null, "The flight event is acknowledged, but the same message also produced a bag event that is not.");
        var rest = (await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", Ct))!.Where(e => e.TextMessageId == flightMessage).ToList();
        await client.PostAsJsonAsync("/api/parsedmessages/consumed", new { ids = rest.Select(e => e.Id).ToArray() }, Ct);
        Check.True(await ConsumedAtAsync(flightMessage) is not null, "Flight and bag events both acknowledged: consumed.");

        await client.PostAsJsonAsync("/api/parsedmessages/consumed", new { ids = departure.Select(e => e.Id).ToArray() }, Ct);
        Check.True(await ConsumedAtAsync(departureMessage) == consumedAt, "Acknowledging again does not move ConsumedAt.");

        var resend = await client.PostAsJsonAsync("/api/textmessages", new { message = departureRaw }, Ct);
        Check.True((await resend.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(Ct))!.ProcessingStatus == "DUPLICATE", "The resend is a duplicate.");
        await using var check = PostgresFixture.CreateContext(cs);
        var row = await check.TextMessages.SingleAsync(m => m.Id == departureMessage, Ct);
        Check.True(row.ConsumedAt == consumedAt && row.ProcessingStatus == "PARSED" && row.DuplicateCount == 1, "A resend leaves ConsumedAt and the status as they were.");
    }

    [Fact(DisplayName = "Postgres: the migration backfills ProcessingStatus (PARSED, FAILED, DUPLICATE, RECEIVED) and ConsumedAt from the consumed events of existing rows")]
    public async Task Migration_backfills_existing_rows()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var migrations = db.GetService<IMigrationsAssembly>().Migrations.Keys.Order().ToList();
        var target = migrations[migrations.FindIndex(m => m.EndsWith("_TextMessageProcessingStatus", StringComparison.Ordinal)) - 1];
        await db.GetService<IMigrator>().MigrateAsync(target, Ct);

        var consumedTime = new DateTime(2026, 12, 10, 9, 30, 0, DateTimeKind.Utc);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ops."TextMessages" ("Id", "Header_Identifier", "Footer_EndIdentifier", "Message", "Status", "ReceivedAtUtc", "AttemptCount", "MessageType", "SenderKey", "TextHash", "LastReceivedAt", "DuplicateCount") OVERRIDING SYSTEM VALUE VALUES
              (1, 'BSM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BSM', 's', 'h1', {T0}, 0),
              (2, 'BSM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BSM', 's', 'h2', {T0}, 0),
              (3, 'BSM', 'END', 'x', 'ERROR',     {T0}, 1, 'BSM', 's', 'h3', {T0}, 0),
              (4, 'BSM', 'END', 'x', 'NOT_PROCESSED', {T0}, 0, 'BSM', 's', 'h4', {T0}, 0),
              (5, 'BSM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BSM', 's', 'h1#5', {T0}, 0),
              (6, 'BSM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BSM', 's', 'h6', {T0}, 0),
              (7, 'BSM', 'END', 'x', 'ERROR',     {T0}, 1, 'BSM', 's', 'h7', {T0}, 0);
            INSERT INTO ops."MessageErrors" ("MessageId", "ErrorCode", "CreatedAtUtc") VALUES (3, 'E', {T0});
            INSERT INTO ops."ParsedDepartureBaggages" ("TagNumber", "AirlineCode", "FlightNumber", "FlightDate", "Status", "StatusChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
              VALUES ('0220123456', 'LH', '400', '12NOV', 'ACTIVE', {T0}, 1, {T0}, 0, {T0}, {T0});
            INSERT INTO ops."DepartureBaggageEvents" ("ParsedDepartureBaggageId", "TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed", "ConsumedAt")
              SELECT b."Id", '022012345' || n, 'BSM', m, {T0}, 0, true, 'FRA', 'LH', '400', '12NOV', jsonb_build_object(), {T0}, c, CASE WHEN c THEN {consumedTime} END
              FROM ops."ParsedDepartureBaggages" b, (VALUES (1, true, 1), (2, false, 2), (6, true, 3), (6, false, 4), (7, true, 5)) AS v(m, c, n);
            """, Ct);

        await db.Database.MigrateAsync(Ct);

        var rows = await db.TextMessages.AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
        Check.SequenceEqual(["PARSED", "PARSED", "FAILED", "RECEIVED", "DUPLICATE", "PARSED", "PARSED"], rows.Select(m => m.ProcessingStatus),
            "Finished without errors or with events: PARSED; errors and no events: FAILED; not finished: RECEIVED; folded copy: DUPLICATE.");
        Check.True(rows[0].ConsumedAt == consumedTime, "Message 1: its only event was consumed.");
        Check.True(rows[1].ConsumedAt is null, "Message 2: an event is outstanding.");
        Check.True(rows[5].ConsumedAt is null, "Message 6: one of two events is outstanding.");
        Check.True(rows[6].ConsumedAt == consumedTime && rows.Count(m => m.ConsumedAt is not null) == 2, "Message 7: parsed (events) and consumed; messages without events stay null.");
    }
}
