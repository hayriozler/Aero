using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>The daily purge of old text messages, on a real PostgreSQL database (cascade, ExecuteDelete).</summary>
[Trait("Kind", "Postgres")]
public class RetentionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    // The purge runs on 1 May; a message of T0 (10 December) is 142 days old then.
    private static readonly DateTime _now = new(2027, 5, 1, 3, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<TextMessagePurgeResult> PurgeAsync(TextMessageParserDbContext db, DateTime? now = null, int days = 90, int windowDays = 7) =>
        new TextMessagePurge(db, Options.Create(new MessageRetentionOptions { Days = days }),
            Options.Create(new DuplicateDetectionOptions { Window = TimeSpan.FromDays(windowDays) }))
            .PurgeAsync(now ?? _now, Token);

    private static async Task PublishAllAsync(TextMessageParserDbContext db)
    {
        await db.DepartureBaggageEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true), Token);
        await db.ArrivalBaggageEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true), Token);
        await db.DepartureFlightEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true), Token);
    }

    private static Task<List<long>> MessageIdsAsync(TextMessageParserDbContext db) =>
        db.TextMessages.OrderBy(m => m.Id).Select(m => m.Id).ToListAsync(Token);

    private static string Bag(int serial) => BsmText(V, F, $".N/0220{serial:D6}001", P);

    private static string Bcm(string type, string date, string destination) => BcmText(type, V, $".F/LH400/{date}/{destination}");

    private static TextMessage Unprocessed(string raw, DateTime receivedAtUtc)
    {
        var (header, footer) = raw.GetMessageIdentifier();
        return TextMessage.Create(raw, header, footer, "client-a", receivedAtUtc);
    }

    // As the processing service leaves it: MessagePipeline writes the events but does not claim and complete the message.
    private static async Task<TextMessageIntakeResult> ProcessedAsync(TextMessageParserDbContext db, string raw, DateTime receivedAtUtc)
    {
        var stored = await SendAsync(db, raw, receivedAtUtc);
        await db.TextMessages.Where(m => m.Id == stored.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, TextMessageStatus.Processed), Token);
        return stored;
    }

    [Fact(DisplayName = "Retention: a message older than 90 days goes with its errors and events, a younger one stays")]
    public async Task Old_messages_go_with_errors_and_events()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var oldBag = await ProcessedAsync(db, Bag(1), _now.AddDays(-91));
        var oldArrival = await ProcessedAsync(db, BsmText(".V/1XFRA", ".I/LH100/11NOV/JFK/Y", N2, P), _now.AddDays(-91));
        var young = await ProcessedAsync(db, Bag(3), _now.AddDays(-89));
        db.ParsedMessageErrors.Add(ParsedMessageError.Create(oldBag.Id, "X", "text"));
        db.ParsedElementErrors.Add(ParsedElementError.Create(oldBag.Id, "Y", ".P/DOE/JOHN"));
        await db.SaveChangesAsync(Token);
        await PublishAllAsync(db);
        Check.Equal(1, await db.ArrivalBaggageEvents.CountAsync(e => e.TextMessageId == oldArrival.Id, Token), "An arrival event to delete.");

        var result = await PurgeAsync(db);

        Check.Equal(new TextMessagePurgeResult(2, 0), result, "The two old messages.");
        Check.SequenceEqual([young.Id], await MessageIdsAsync(db), "The young one stays.");
        Check.Equal(0, await db.ParsedMessageErrors.CountAsync(Token), "Message errors.");
        Check.Equal(0, await db.ParsedElementErrors.CountAsync(Token), "Element errors.");
        Check.Equal(0, await db.ArrivalBaggageEvents.CountAsync(Token), "Arrival events.");
        Check.SequenceEqual([young.Id], await db.DepartureBaggageEvents.Select(e => e.TextMessageId).ToListAsync(Token), "Departure events.");
    }

    [Fact(DisplayName = "Retention: the age is the configured number of days")]
    public async Task Days_are_configurable()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await ProcessedAsync(db, Bag(1), _now.AddDays(-31));
        var young = await ProcessedAsync(db, Bag(2), _now.AddDays(-29));
        await PublishAllAsync(db);

        Check.Equal(1, (await PurgeAsync(db, days: 30)).Deleted, "Older than 30 days.");
        Check.SequenceEqual([young.Id], await MessageIdsAsync(db), "Younger than 30 days.");
    }

    [Fact(DisplayName = "Retention: a message with an unpublished departure, arrival or flight event stays until it is published")]
    public async Task Unpublished_events_keep_their_message()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await ProcessedAsync(db, Bag(1), T0);
        await ProcessedAsync(db, BsmText(".V/1XFRA", ".I/LH100/11NOV/JFK/Y", N2, P), T0);
        var flight = await ProcessedAsync(db, Bcm("FOM", "10DEC", "JFK"), T0);
        // Only the flight event of the BCM is left to publish.
        await db.DepartureBaggageEvents.Where(e => e.TextMessageId == flight.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true), Token);

        Check.Equal(new TextMessagePurgeResult(0, 3), await PurgeAsync(db), "All three wait for the broker.");

        await PublishAllAsync(db);
        Check.Equal(new TextMessagePurgeResult(3, 0), await PurgeAsync(db), "Published.");
    }

    [Fact(DisplayName = "Retention: an old event that is never published (not applied, not a BPM) does not keep its message")]
    public async Task Never_published_events_do_not_keep_their_message()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await ProcessedAsync(db, Bag(1), T0);
        await db.DepartureBaggageEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.Applied, false), Token);

        Check.Equal(new TextMessagePurgeResult(1, 0), await PurgeAsync(db), "Nothing will ever publish it.");
    }

    [Fact(DisplayName = "Retention: a message waiting to be processed or being processed stays; a failed one goes")]
    public async Task Waiting_messages_stay()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var processing = await ReceiveAsync(db, Bag(1), T0);
        Check.SequenceEqual([processing.Id], await db.ClaimPendingAsync(T0, 1, Token), "Claimed.");
        var waiting = await ReceiveAsync(db, Bag(2), T0);
        var failed = Unprocessed(Bag(3), T0);
        db.TextMessages.Add(failed);
        await db.SaveChangesAsync(Token);
        await db.TextMessages.Where(m => m.Id == failed.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, TextMessageStatus.Error), Token);

        Check.Equal(1, (await PurgeAsync(db)).Deleted, "Only the failed one.");
        Check.SequenceEqual([processing.Id, waiting.Id], await MessageIdsAsync(db), "Still to be processed.");
    }

    [Fact(DisplayName = "Retention: a message still being resent stays, so the next resend is still a duplicate")]
    public async Task Recently_resent_messages_stay()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await ProcessedAsync(db, Bag(1), _now.AddDays(-95));
        // Each resend within the window of the one before.
        for (var age = 90; age >= 6; age -= 6)
            await ReceiveAsync(db, Bag(1), _now.AddDays(-age));
        await PublishAllAsync(db);

        Check.Equal(0, (await PurgeAsync(db)).Deleted, "Last received 6 days ago.");
        Check.True((await ReceiveAsync(db, Bag(1), _now)).IsDuplicate, "Still recognised.");
        Check.Equal(1, (await PurgeAsync(db, _now.AddDays(8))).Deleted, "Outside the window.");
    }

    [Theory(DisplayName = "Retention: the last FOM/FCM of a flight dated today or later stays; superseded and past ones go")]
    [InlineData("02MAY", true)]
    [InlineData("01MAY", true)]
    [InlineData("30APR", true)]
    [InlineData("29APR", false)]
    public async Task Latest_flight_event_of_an_open_flight_stays(string date, bool open)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var received = _now.AddDays(-100);
        await ProcessedAsync(db, Bcm("FOM", date, "JFK"), received);
        var last = await ProcessedAsync(db, Bcm("FCM", date, "EWR"), received.AddMinutes(1));
        await PublishAllAsync(db);

        await PurgeAsync(db);

        Check.SequenceEqual(open ? [last.Id] : [], await MessageIdsAsync(db), "Only the last one of an open flight.");

        // The next BCM of the flight still knows both destinations.
        await ProcessedAsync(db, Bcm("FOM", date, "BOS"), _now);
        var newest = await db.DepartureFlightEvents.OrderByDescending(e => e.Id).FirstAsync(Token);
        Check.SequenceEqual(open ? ["JFK", "BOS"] : ["BOS"], newest.Destinations, "Destinations.");
    }

    [Fact(DisplayName = "Retention: more messages than one batch are all deleted")]
    public async Task Deletes_in_batches()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var count = TextMessagePurge.BatchSize * 2 + 1;
        db.TextMessages.AddRange(Enumerable.Range(1, count).Select(i => Unprocessed(Bag(i), T0)));
        await db.SaveChangesAsync(Token);
        await db.TextMessages.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, TextMessageStatus.Processed), Token);

        Check.Equal(count, (await PurgeAsync(db)).Deleted, "All of them.");
        Check.Equal(0, await db.TextMessages.CountAsync(Token), "None left.");
    }

    [Fact(DisplayName = "Retention: the daily run purges the database of each tenant with the configured days")]
    public async Task Service_purges_per_tenant()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await ProcessedAsync(db, Bag(1), DateTime.UtcNow.AddDays(-91));
        var young = await ProcessedAsync(db, Bag(2), DateTime.UtcNow.AddDays(-89));
        await PublishAllAsync(db);

        using var factory = new ApiFactory(removeProcessingService: true, cs);
        var service = ActivatorUtilities.CreateInstance<MessageRetentionService>(factory.Services);

        Check.True(await service.PurgeTenantsAsync(Token), "The run succeeds.");
        Check.SequenceEqual([young.Id], await MessageIdsAsync(db), "Default of 90 days.");
    }
}
