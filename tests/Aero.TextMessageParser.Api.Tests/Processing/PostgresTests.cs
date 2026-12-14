using System.Net;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>Tests on a real PostgreSQL database (Docker): unique indexes, concurrency, ExecuteUpdate.</summary>
[Trait("Kind", "Postgres")]
public class PostgresTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact(DisplayName = "Postgres: the same message sent concurrently from 24 requests is one TextMessages row, DuplicateCount 23, one answer is new")]
    public async Task Concurrent_duplicate_insert_stores_one_row()
    {
        const int Requests = 24;
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var raw = BsmText(V, F, N1, P);

        using var start = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, Requests).Select(i => Task.Run(async () =>
        {
            await using var db = PostgresFixture.CreateContext(cs);
            start.Wait();
            return await ReceiveAsync(db, raw, DateTime.UtcNow.AddMilliseconds(i));
        })).ToList();
        start.Set();
        var results = await Task.WhenAll(tasks);

        await using var check = PostgresFixture.CreateContext(cs);
        var message = await check.TextMessages.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(Requests - 1, message.DuplicateCount, "Every other request is counted exactly once, none is lost.");
        Check.Equal(1, results.Count(r => !r.IsDuplicate), "Exactly one request stored the message.");
        Check.True(results.All(r => r.Id == message.Id), "Everyone gets the id of the stored message.");
    }

    [Fact(DisplayName = "Postgres: after the duplicate window, the same message sent concurrently is one new row and the rest are its resends")]
    public async Task Concurrent_copies_after_the_window_store_one_new_row()
    {
        const int Requests = 24;
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var raw = BsmText(V, F, N1, P);
        await using (var db = PostgresFixture.CreateContext(cs))
            await ReceiveAsync(db, raw, T0);

        using var start = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, Requests).Select(i => Task.Run(async () =>
        {
            await using var db = PostgresFixture.CreateContext(cs);
            start.Wait();
            return await ReceiveAsync(db, raw, T0.AddYears(1).AddMilliseconds(i));
        })).ToList();
        start.Set();
        var results = await Task.WhenAll(tasks);

        await using var check = PostgresFixture.CreateContext(cs);
        var rows = await check.TextMessages.OrderBy(m => m.DedupSequence).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([0, 1], rows.Select(m => m.DedupSequence), "The old row and one new one.");
        Check.SequenceEqual([0, Requests - 1], rows.Select(m => m.DuplicateCount), "All other copies count on the new row.");
        Check.Equal(1, results.Count(r => !r.IsDuplicate), "Exactly one request stored the message.");
        Check.True(results.All(r => r.Id == rows[1].Id), "Everyone gets the id of the new row.");
    }

    [Fact(DisplayName = "Postgres: the unique indexes reject a second event for the same message and bag, and a second row for the same text")]
    public async Task Unique_indexes_reject_duplicates()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var stored = await SendAsync(db, BsmText(V, F, N1, P), T0);

        await using var other = PostgresFixture.CreateContext(cs);
        await Assert.ThrowsAsync<DbUpdateException>(() => ProcessAsync(other, stored.Id));

        var (header, footer) = BsmText(V, F, N1, P).GetMessageIdentifier();
        await using var third = PostgresFixture.CreateContext(cs);
        third.TextMessages.Add(TextMessage.Create(BsmText(V, F, N1, P), header, footer, "client-a"));
        await Assert.ThrowsAsync<DbUpdateException>(() => third.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Postgres: resending a message through the API 5 times gives one row, one event; the feed and the acknowledgement work")]
    public async Task Api_resend_feed_and_acknowledge()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();
        var raw = BsmText(V, F, N1, P);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/textmessages", new { message = raw }, TestContext.Current.CancellationToken)).StatusCode);
        Check.SequenceEqual([HttpStatusCode.Accepted, .. Enumerable.Repeat(HttpStatusCode.OK, 4)], statuses, "New, then four resends.");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TextMessageParserDbContext>();
            var message = await db.TextMessages.SingleAsync(TestContext.Current.CancellationToken);
            Check.Equal(4, message.DuplicateCount, "N-1 resends counted.");
            await ProcessAsync(db, message.Id);
        }

        var feed = (await CapturingPublisher.PublishAllAsync(cs)).Departures;
        Check.Equal(1, feed.Count, "One message for one bag.");
        Check.Equal("JOHN DOE", feed[0].Passenger?.Name, "Passenger from the event data (jsonb).");
        Check.Equal(0, (await CapturingPublisher.PublishAllAsync(cs)).Messages.Count, "A confirmed event is not published again.");
    }

    [Fact(DisplayName = "Postgres: the SQL normalisation of the migration gives the same hash as TextMessageHash")]
    public async Task Sql_hash_equals_csharp_hash()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var texts = new[]
        {
            "BSM\n.V/7LFRA\n.F/LH400/12NOV/JFK/Y\n.N/0220123456001\n.P/DOE/JOHN\nENDBSM",
            "BSM\r\n.V/7LFRA  \r\n\r\n .F/LH400/12NOV/JFK/Y\t\r\n.N/0220123456001\r\n.P/DOE   JOHN\r\nENDBSM\r\n\r\n",
            "  BSM\r.V/7LFRA\r.N/0220123456001\r\r\r.P/DOE/JOHN \rENDBSM  "
        };
        foreach (var text in texts)
        {
            var sql = await db.Database
                .SqlQuery<string>($$"""
                    SELECT encode(sha256(convert_to(regexp_replace(regexp_replace(regexp_replace(regexp_replace(regexp_replace({{text}}, '\r\n|\r', E'\n', 'g'), '[ \t\f\v]+', ' ', 'g'), ' ?\n ?', E'\n', 'g'), '\n{2,}', E'\n', 'g'), '^[ \n]+|[ \n]+$', '', 'g'), 'UTF8')), 'hex') AS "Value"
                    """)
                .SingleAsync(TestContext.Current.CancellationToken);
            Check.Equal(TextMessageHash.Compute(text, "BSM"), sql, "Migration SQL and C# must normalise alike.");
        }
    }
}
