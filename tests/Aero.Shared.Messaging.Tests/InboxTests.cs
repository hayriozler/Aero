using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Messaging.Tests;

public sealed class InboxTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<InboxTestHost> HostAsync() => new(await postgres.CreateDatabaseAsync());

    [Fact]
    public async Task The_same_message_of_a_source_is_stored_once()
    {
        await using var host = await HostAsync();
        var envelope = InboxTestHost.Envelope("a");

        Assert.True(await host.AcceptAsync(envelope));
        Assert.False(await host.AcceptAsync(envelope));
        Assert.True(await host.AcceptAsync(envelope, source: "another"));

        Assert.Equal(2, (await host.RowsAsync()).Count);
    }

    [Fact]
    public async Task Concurrent_accepts_of_one_message_store_one_row()
    {
        await using var host = await HostAsync();
        var envelope = InboxTestHost.Envelope("a");

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => host.AcceptAsync(envelope)));

        Assert.Single(results, stored => stored);
        Assert.Single(await host.RowsAsync());
    }

    [Fact]
    public async Task A_message_delivered_again_after_it_was_handled_is_not_applied_again()
    {
        // The sender stopped before it could acknowledge, so it sends the message once more.
        await using var host = await HostAsync();
        var envelope = InboxTestHost.Envelope("a");
        await host.AcceptAsync(envelope);
        await host.ProcessAsync();

        Assert.False(await host.AcceptAsync(envelope));
        Assert.Equal(0, (await host.ProcessAsync()).Total);

        Assert.Equal(["a"], await host.EffectsAsync());
        var row = Assert.Single(await host.RowsAsync());
        Assert.Equal(InboxStatus.Processed, row.Status);
        Assert.NotNull(row.ProcessedAtUtc);
    }

    [Fact]
    public async Task A_message_that_waits_and_blocks_holds_back_its_ordering_key_until_it_is_woken()
    {
        await using var host = await HostAsync();
        var flightKnown = false;
        var apply = host.Handle;
        host.Handle = (db, store, name, ct) => !flightKnown && name.StartsWith("flight-1", StringComparison.Ordinal)
            ? Task.FromResult(InboxResult.Wait("flight:XX1", blocksOrderingKey: true))
            : apply(db, store, name, ct);
        await host.AcceptAsync("flight-1 BSM", "flight-1");
        await host.AcceptAsync("flight-1 BSM DEL", "flight-1");
        await host.AcceptAsync("other flight", "flight-2");

        var first = await host.ProcessAsync();

        Assert.Equal((1, 1), (first.Waiting, first.Processed));
        Assert.Equal(["other flight"], await host.EffectsAsync());

        flightKnown = true;
        Assert.Equal(1, await host.QueryAsync((_, store) => store.WakeAsync("flight:XX1", Ct)));
        await host.ProcessAsync();

        Assert.Equal(["other flight", "flight-1 BSM", "flight-1 BSM DEL"], await host.EffectsAsync());
    }

    [Fact]
    public async Task A_message_that_waits_without_blocking_lets_the_one_it_waits_for_pass()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        host.Handle = async (db, store, name, ct) =>
        {
            if (name == "BPM" && !await db.Effects.AnyAsync(e => e.Name == "BSM", ct))
                return InboxResult.Wait("bag:1", blocksOrderingKey: false);
            var result = await apply(db, store, name, ct);
            if (name == "BSM")
                await store.WakeAsync("bag:1", ct); // In the handler's transaction.
            return result;
        };
        await host.AcceptAsync("BPM");
        await host.AcceptAsync("BSM");

        await host.ProcessAsync();

        Assert.Equal(["BSM", "BPM"], await host.EffectsAsync());
        Assert.All(await host.RowsAsync(), row => Assert.Equal(InboxStatus.Processed, row.Status));
    }

    [Fact]
    public async Task A_waiting_message_is_tried_again_after_a_while_also_without_a_wake()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        var ready = false;
        host.Handle = (db, store, name, ct) => ready ? apply(db, store, name, ct)
            : Task.FromResult(InboxResult.Wait("flight:XX1", blocksOrderingKey: true));
        await host.AcceptAsync("a");
        await host.ProcessAsync();
        ready = true;

        host.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(InboxStep.Idle, await host.ProcessNextAsync());
        host.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(InboxStep.Processed, await host.ProcessNextAsync());
    }

    [Fact]
    public async Task A_message_still_waiting_at_its_expiry_is_expired_and_frees_its_key()
    {
        await using var host = await HostAsync();
        var expires = host.Clock.GetUtcNow().AddDays(7);
        var apply = host.Handle;
        host.Handle = (db, store, name, ct) => name == "orphan"
            ? Task.FromResult(InboxResult.Wait("flight:XX1", blocksOrderingKey: true, expires))
            : apply(db, store, name, ct);
        await host.AcceptAsync("orphan");
        await host.AcceptAsync("behind");
        await host.ProcessAsync();

        host.Clock.Advance(TimeSpan.FromDays(7));
        var run = await host.ProcessAsync();

        Assert.Equal((1, 1), (run.Expired, run.Processed));
        Assert.Equal(["behind"], await host.EffectsAsync());
        Assert.Equal(InboxStatus.Expired, (await host.RowsAsync())[0].Status);
    }

    [Fact]
    public async Task A_message_that_keeps_failing_is_dead_after_the_last_attempt_and_the_stream_continues()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        host.Handle = async (db, store, name, ct) =>
        {
            var result = await apply(db, store, name, ct); // Saved, then the failure rolls it back.
            return name == "poison" ? throw new InvalidOperationException("cannot do this") : result;
        };
        await host.AcceptAsync("poison");
        await host.AcceptAsync("behind");

        for (var attempt = 1; attempt < 8; attempt++)
        {
            Assert.Equal(InboxStep.Failed, await host.ProcessNextAsync());
            // Not due yet, and what is behind it in the same key must not overtake.
            Assert.Equal(InboxStep.Idle, await host.ProcessNextAsync());
            host.Clock.Advance(TimeSpan.FromMinutes(5));
        }
        Assert.Equal(InboxStep.Dead, await host.ProcessNextAsync());
        Assert.Equal(InboxStep.Processed, await host.ProcessNextAsync());

        Assert.Equal(["behind"], await host.EffectsAsync());
        var poison = (await host.RowsAsync())[0];
        Assert.Equal((InboxStatus.Dead, 8), (poison.Status, poison.Attempts));
        Assert.Equal("InvalidOperationException", poison.LastError);
    }

    [Fact]
    public async Task A_waiting_message_that_fails_on_its_retry_still_does_not_block_its_key()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        var broken = false;
        host.Handle = (db, store, name, ct) => name != "BPM" ? apply(db, store, name, ct)
            : broken ? throw new InvalidOperationException("broken")
            : Task.FromResult(InboxResult.Wait("bag:1", blocksOrderingKey: false));
        await host.AcceptAsync("BPM");
        await host.ProcessAsync();

        broken = true;
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(InboxStep.Failed, await host.ProcessNextAsync());
        await host.AcceptAsync("BSM");
        Assert.Equal(InboxStep.Processed, await host.ProcessNextAsync());

        Assert.Equal(["BSM"], await host.EffectsAsync());
    }

    [Fact]
    public async Task A_message_no_handler_takes_is_dead_at_once()
    {
        await using var host = await HostAsync();
        await host.AcceptAsync(InboxTestHost.Envelope("a") with { Version = 2 });

        Assert.Equal(InboxStep.Dead, await host.ProcessNextAsync());

        Assert.Contains("version 2", Assert.Single(await host.RowsAsync()).LastError);
    }

    [Fact]
    public async Task Neither_the_stored_error_nor_the_log_of_a_failure_quotes_the_message()
    {
        await using var host = await HostAsync();
        host.Handle = (_, _, name, _) => throw new InvalidOperationException($"No seat for {name}", new FormatException($"'{name}' is no number"));
        await host.AcceptAsync("DOE/JOHN");

        Assert.Equal(InboxStep.Failed, await host.ProcessNextAsync());

        Assert.Equal("InvalidOperationException, caused by FormatException", Assert.Single(await host.RowsAsync()).LastError);
        var line = Assert.Single(host.Logs, l => l.Contains("failed, attempt 1", StringComparison.Ordinal));
        Assert.Contains("InvalidOperationException, caused by FormatException", line);
        Assert.DoesNotContain(host.Logs, l => l.Contains("DOE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_database_error_is_stored_with_its_state_only()
    {
        await using var host = await HostAsync();
        host.Handle = async (db, _, _, ct) =>
        {
            await db.Database.ExecuteSqlRawAsync("DO $$ BEGIN RAISE EXCEPTION 'DOE/JOHN' USING ERRCODE = '23505'; END $$", ct);
            return InboxResult.Done;
        };
        await host.AcceptAsync("a");

        await host.ProcessNextAsync();

        Assert.Equal("PostgresException (SQLSTATE 23505)", Assert.Single(await host.RowsAsync()).LastError);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("InvalidOperationException: seat of DOE/JOHN", "InvalidOperationException")]
    [InlineData("The payload is not a message envelope: 'D' is invalid", "The payload is not a message envelope")]
    [InlineData("No handler for message type x version 2.", "No handler for message type x version 2.")]
    public void Stored_errors_of_earlier_builds_are_shown_without_their_message(string? stored, string? shown) =>
        Assert.Equal(shown, InboxErrors.Shown(stored));

    [Fact]
    public async Task A_transient_database_error_restarts_the_transaction_and_leaves_nothing_behind()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        var calls = 0;
        host.Handle = async (db, store, name, ct) =>
        {
            var result = await apply(db, store, name, ct);
            if (++calls == 1) // serialization_failure, raised by the server inside the transaction
                await db.Database.ExecuteSqlRawAsync("DO $$ BEGIN RAISE EXCEPTION USING ERRCODE = '40001'; END $$", ct);
            return result;
        };
        await host.AcceptAsync("a");

        Assert.Equal(InboxStep.Processed, await host.ProcessNextAsync());

        Assert.Equal(2, calls);
        Assert.Equal(["a"], await host.EffectsAsync());
        Assert.Equal(0, Assert.Single(await host.RowsAsync()).Attempts);
    }

    [Fact]
    public async Task While_one_processor_handles_a_message_another_one_stands_back()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var calls = 0;
        host.Handle = async (db, store, name, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1) // Only the first is held, so a second one that gets in fails the test.
            {
                entered.SetResult();
                await release.Task.WaitAsync(ct);
            }
            return await apply(db, store, name, ct);
        };
        await host.AcceptAsync("a");
        await host.AcceptAsync("b", "flight-2");

        var first = host.ProcessNextAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var second = await host.ProcessNextAsync();
        release.SetResult();

        Assert.Equal(InboxStep.Busy, second);
        Assert.Equal(InboxStep.Processed, await first);
        Assert.Equal(["a"], await host.EffectsAsync());
    }

    [Fact]
    public async Task Two_processors_on_one_database_never_apply_a_message_twice_and_keep_the_order()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var one = new InboxTestHost(connectionString);
        await using var two = new InboxTestHost(connectionString);
        var names = Enumerable.Range(0, 60).Select(i => $"{i % 3}:{i:D2}").ToList();
        foreach (var name in names)
            await one.AcceptAsync(name, name[..1]);

        static async Task DrainAsync(InboxTestHost host)
        {
            InboxStep step;
            while ((step = await host.ProcessNextAsync()) != InboxStep.Idle)
                Assert.True(step is InboxStep.Processed or InboxStep.Busy, step.ToString());
        }

        await Task.WhenAll(DrainAsync(one), DrainAsync(two));

        var effects = await one.EffectsAsync();
        Assert.Equal(names.Order(), effects.Order());
        foreach (var key in effects.GroupBy(e => e[..1]))
            Assert.Equal(key.Order(), key);
    }

    [Fact]
    public async Task A_message_handled_by_its_receiver_is_recorded_once_with_that_work()
    {
        await using var host = await HostAsync();
        var envelope = InboxTestHost.Envelope("scan");

        Task<bool> HandleInlineAsync(bool commit) => host.QueryAsync(async (_, store) =>
        {
            var strategy = store.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await store.BeginTransactionAsync(Ct);
                var first = await store.AcceptProcessedAsync("device:1", envelope, Ct);
                if (commit)
                    await transaction.CommitAsync(Ct);
                return first;
            });
        });

        Assert.True(await HandleInlineAsync(commit: false));
        Assert.True(await HandleInlineAsync(commit: true)); // The rolled back attempt left no trace.
        Assert.False(await HandleInlineAsync(commit: true));

        Assert.Equal(InboxStatus.Processed, Assert.Single(await host.RowsAsync()).Status);
        Assert.Equal(InboxStep.Idle, await host.ProcessNextAsync());
    }

    [Fact]
    public async Task Requeue_brings_back_closed_failures_and_purge_keeps_each_state_for_its_time()
    {
        await using var host = await HostAsync();
        var apply = host.Handle;
        host.Handle = (db, store, name, ct) => name switch
        {
            "skipped" => Task.FromResult(InboxResult.Skipped),
            "expired" => Task.FromResult(InboxResult.Wait("k", blocksOrderingKey: false, host.Clock.GetUtcNow())),
            "waiting" => Task.FromResult(InboxResult.Wait("k", blocksOrderingKey: false)),
            _ => apply(db, store, name, ct)
        };
        foreach (var name in new[] { "processed", "skipped", "expired", "waiting" })
            await host.AcceptAsync(name, name);
        await host.AcceptAsync(InboxTestHost.Envelope("dead", "dead") with { Type = "unknown" });
        await host.ProcessAsync();
        var rows = await host.RowsAsync();
        Assert.Equal([InboxStatus.Processed, InboxStatus.Skipped, InboxStatus.Expired, InboxStatus.Waiting, InboxStatus.Dead],
            rows.Select(r => r.Status));

        Task<int> PurgeAsync() => host.QueryAsync((_, store) => store.PurgeAsync(host.Clock.GetUtcNow(), Ct));
        host.Clock.Advance(TimeSpan.FromDays(29));
        Assert.Equal(0, await PurgeAsync());
        host.Clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(3, await PurgeAsync()); // processed, skipped, expired

        Assert.Equal(1, await host.QueryAsync((_, store) => store.RequeueAsync([.. rows.Select(r => r.Id)], Ct)));
        var dead = (await host.RowsAsync())[1];
        Assert.Equal((InboxStatus.Pending, 0), (dead.Status, dead.Attempts));
        Assert.Null(dead.ProcessedAtUtc);

        await host.ProcessAsync(); // Still unknown: dead again, now.
        host.Clock.Advance(TimeSpan.FromDays(91));
        Assert.Equal(1, await PurgeAsync());
        Assert.Equal(InboxStatus.Waiting, Assert.Single(await host.RowsAsync()).Status); // Open messages are never purged.
    }

    [Fact]
    public async Task The_table_has_the_agreed_columns_and_indexes()
    {
        await using var host = await HostAsync();

        var columns = await host.QueryAsync((db, _) => db.Database.SqlQuery<string>(
            $"SELECT column_name || ' ' || data_type AS \"Value\" FROM information_schema.columns WHERE table_schema = 'messaging' AND table_name = 'InboxMessages'")
            .ToListAsync(Ct));
        var indexes = await host.QueryAsync((db, _) => db.Database.SqlQuery<string>(
            $"SELECT indexdef AS \"Value\" FROM pg_indexes WHERE schemaname = 'messaging' AND tablename = 'InboxMessages'").ToListAsync(Ct));

        Assert.Equal(
        [
            "Attempts integer", "BlocksKey boolean", "Id bigint", "LastError character varying", "MessageId uuid",
            "NextAttemptAtUtc timestamp with time zone", "OccurredAtUtc timestamp with time zone", "OrderingKey character varying",
            "Payload jsonb", "ProcessedAtUtc timestamp with time zone", "ReceivedAtUtc timestamp with time zone", "Replay boolean",
            "Source character varying", "Status character varying", "Type character varying", "Version integer",
            "WaitingFor character varying"
        ], columns.Order(StringComparer.Ordinal));
        Assert.Contains(indexes, i => i.Contains("UNIQUE") && i.Contains("(\"Source\", \"MessageId\")"));
        Assert.Contains(indexes, i => i.Contains("(\"Id\") WHERE"));
        Assert.Contains(indexes, i => i.Contains("(\"OrderingKey\", \"Id\") WHERE"));
        Assert.Contains(indexes, i => i.Contains("(\"WaitingFor\") WHERE"));
    }
}
