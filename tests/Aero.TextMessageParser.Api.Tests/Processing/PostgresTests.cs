using System.Net;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Contracts.Responses;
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

    [Fact(DisplayName = "Postgres: the unique index on bags is the final guard; two messages creating the same bag at the same time end in one row")]
    public async Task Concurrent_processing_creates_one_bag()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        long idA, idB;
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            idA = (await ReceiveAsync(db, BsmText(V, F, N1, P, ".S/Y/12A/C/001"), T0)).Id;
            idB = (await ReceiveAsync(db, BsmText(V, F, N1, P, ".S/Y/14C/C/001"), T0.AddMinutes(1))).Id;
        }

        async Task<Exception?> Process(long id)
        {
            try
            {
                await using var db = PostgresFixture.CreateContext(cs);
                await ProcessAsync(db, id);
                return null;
            }
            catch (Exception ex) { return ex; }
        }
        var failures = (await Task.WhenAll(Process(idA), Process(idB))).Where(e => e is not null).ToList();
        Check.True(failures.All(e => FailureClassifier.IsTransient(e!)), "A lost race is a database failure the service retries, nothing else.");
        // The service retries the message that lost; it now finds the bag and updates it.
        foreach (var _ in failures)
            await Retry(cs, idA, idB);

        await using var check = PostgresFixture.CreateContext(cs);
        Check.Equal(1, await check.ParsedDepartureBaggages.CountAsync(TestContext.Current.CancellationToken), "One bag row, whatever the interleaving.");
        Check.Equal(1, await check.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken), "One passenger row.");
        Check.Equal(2, await check.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "Both messages are in the history.");
        Check.Equal("14C", (await check.ParsedDepartureBaggages.Include(b => b.Passenger).SingleAsync(TestContext.Current.CancellationToken)).Passenger!.SeatNumber, "The newer message wins.");
    }

    private static async Task Retry(string cs, long idA, long idB)
    {
        await using var db = PostgresFixture.CreateContext(cs);
        foreach (var id in new[] { idA, idB })
            if (!await db.DepartureBaggageEvents.AnyAsync(e => e.TextMessageId == id, TestContext.Current.CancellationToken))
                await ProcessAsync(db, id);
    }

    [Fact(DisplayName = "Postgres: the unique indexes reject a second row for the same bag, passenger key and text hash")]
    public async Task Unique_indexes_reject_duplicates()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, BsmText(V, F, N1, P), T0);

        await using var other = PostgresFixture.CreateContext(cs);
        other.ParsedDepartureBaggages.Add(ParsedDepartureBaggage.Create("0220123456", "LH", "400", "12NOV", new DateOnly(2026, 11, 12), 99, T0, 0));
        await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync(TestContext.Current.CancellationToken));

        await using var third = PostgresFixture.CreateContext(cs);
        third.ParsedPassengers.Add(ParsedPassenger.Create(ParsedPassenger.BuildKey(null, "JOHN DOE", "LH", "400", "12NOV", new DateOnly(2026, 11, 12)), "JOHN DOE", null, "LH", "400", "12NOV", new DateOnly(2026, 11, 12)));
        await Assert.ThrowsAsync<DbUpdateException>(() => third.SaveChangesAsync(TestContext.Current.CancellationToken));

        var (header, footer) = BsmText(V, F, N1, P).GetMessageIdentifier();
        await using var fourth = PostgresFixture.CreateContext(cs);
        fourth.TextMessages.Add(TextMessage.Create(BsmText(V, F, N1, P), header, footer, "client-a"));
        await Assert.ThrowsAsync<DbUpdateException>(() => fourth.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Postgres: resending a message through the API 5 times gives one row, one bag; the feed and the acknowledgement work")]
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

        var feed = await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", TestContext.Current.CancellationToken);
        Check.Equal(1, feed!.Count, "One entry for one bag.");
        Check.Equal("JOHN DOE", feed[0].Passenger?.Name, "Passenger from the event data (jsonb).");

        var ack = await client.PostAsJsonAsync("/api/parsedmessages/consumed", new { ids = new[] { feed[0].Id } }, TestContext.Current.CancellationToken);
        Check.Equal(1, (await ack.Content.ReadFromJsonAsync<ConsumedResponse>(TestContext.Current.CancellationToken))!.Updated, "One record acknowledged.");
        var after = await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", TestContext.Current.CancellationToken);
        Check.Equal(0, after!.Count, "Acknowledged events leave the feed.");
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
