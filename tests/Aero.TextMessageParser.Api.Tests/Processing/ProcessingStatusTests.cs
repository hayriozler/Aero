using System.Net;
using Aero.Shared.Contracts.Messaging;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

    [Fact(DisplayName = "Postgres: ConsumedAt is set only when the broker has confirmed every event of the message, once, and a resend never resets it")]
    public async Task Consumed_when_all_events_are_confirmed()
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

        long lastDeparture;
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            var events = await db.DepartureBaggageEvents.Where(e => e.TextMessageId == departureMessage).OrderBy(e => e.Id).Select(e => e.Id).ToListAsync(Ct);
            Check.True(events.Count >= 2, "Several departure events from one message.");
            lastDeparture = events[^1];
        }

        var publisher = new CapturingPublisher
        {
            Refuse = m => m.Type == MessageTypes.DepartureBaggage && m.Data.GetProperty("id").GetInt64() == lastDeparture
        };
        await using (var db = PostgresFixture.CreateContext(cs))
            await Assert.ThrowsAsync<IOException>(() => publisher.RunAsync(db));
        Check.True(await ConsumedAtAsync(departureMessage) is null, "One of two events confirmed: not consumed yet.");
        Check.True(await ConsumedAtAsync(arrivalMessage) is null && await ConsumedAtAsync(flightMessage) is null,
            "The flight event is confirmed, but the same message also produced a bag event that is not.");

        publisher.Refuse = _ => false;
        await using (var db = PostgresFixture.CreateContext(cs))
            await publisher.RunAsync(db);
        var consumedAt = await ConsumedAtAsync(departureMessage);
        Check.True(consumedAt is not null, "All confirmed: consumed.");
        Check.True(await ConsumedAtAsync(arrivalMessage) is not null && await ConsumedAtAsync(flightMessage) is not null, "Every stream counts.");
        Check.Equal(publisher.Messages.Count, publisher.Messages.Select(m => m.MessageId).Distinct().Count(), "Nothing was published twice.");

        await using (var db = PostgresFixture.CreateContext(cs))
            Check.Equal(0, await publisher.RunAsync(db), "Nothing left.");
        Check.True(await ConsumedAtAsync(departureMessage) == consumedAt, "A later run does not move ConsumedAt.");

        var resend = await client.PostAsJsonAsync("/api/textmessages", new { message = departureRaw }, Ct);
        Check.True((await resend.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(Ct))!.ProcessingStatus == "DUPLICATE", "The resend is a duplicate.");
        await using var check = PostgresFixture.CreateContext(cs);
        var row = await check.TextMessages.SingleAsync(m => m.Id == departureMessage, Ct);
        Check.True(row.ConsumedAt == consumedAt && row.ProcessingStatus == "PARSED" && row.DuplicateCount == 1, "A resend leaves ConsumedAt and the status as they were.");
    }
}
