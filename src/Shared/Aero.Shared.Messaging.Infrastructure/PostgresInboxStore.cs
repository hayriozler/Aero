using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Aero.Shared.Messaging.Infrastructure;

internal sealed class PostgresInboxStore(DbContext db, IOptions<InboxOptions> options, TimeProvider clock) : IInboxStore
{
    private readonly InboxOptions _options = options.Value;

    private DbSet<InboxMessage> Messages => db.Set<InboxMessage>();

    public Task<bool> AcceptAsync(string source, MessageEnvelope message, CancellationToken ct) =>
        InsertAsync(source, message, InboxStatus.Pending, ct);

    public Task<bool> AcceptProcessedAsync(string source, MessageEnvelope message, CancellationToken ct) =>
        InsertAsync(source, message, InboxStatus.Processed, ct);

    public Task<InboxMessage?> NextEligibleAsync(DateTimeOffset now, CancellationToken ct)
    {
        var messages = Messages;
        return messages.AsNoTracking()
            .Where(m => (m.Status == InboxStatus.Pending || m.Status == InboxStatus.Waiting)
                && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now)
                && !messages.Any(e => e.OrderingKey == m.OrderingKey && e.Id < m.Id
                    && (e.Status == InboxStatus.Pending || (e.Status == InboxStatus.Waiting && e.BlocksKey))))
            .OrderBy(m => m.Id)
            .FirstOrDefaultAsync(ct);
    }

    public Task<InboxMessage?> FindAsync(long id, CancellationToken ct) =>
        Messages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);

    // An update of just these columns: saving through the change tracker would also write whatever a handler left unsaved.
    public Task SaveStateAsync(InboxMessage message, CancellationToken ct) =>
        Messages.Where(m => m.Id == message.Id).ExecuteUpdateAsync(set => set
            .SetProperty(m => m.Status, message.Status)
            .SetProperty(m => m.WaitingFor, message.WaitingFor)
            .SetProperty(m => m.BlocksKey, message.BlocksKey)
            .SetProperty(m => m.Attempts, message.Attempts)
            .SetProperty(m => m.NextAttemptAtUtc, message.NextAttemptAtUtc)
            .SetProperty(m => m.ProcessedAtUtc, message.ProcessedAtUtc)
            .SetProperty(m => m.LastError, message.LastError), ct);

    public Task<int> WakeAsync(string key, CancellationToken ct) => WakeAsync([key], ct);

    public Task<int> WakeAsync(IReadOnlyCollection<string> keys, CancellationToken ct) =>
        keys.Count == 0
            ? Task.FromResult(0)
            : Messages.Where(m => m.Status == InboxStatus.Waiting && keys.Contains(m.WaitingFor!)).ExecuteUpdateAsync(set => set
                .SetProperty(m => m.Status, InboxStatus.Pending)
                .SetProperty(m => m.WaitingFor, (string?)null)
                .SetProperty(m => m.BlocksKey, false)
                .SetProperty(m => m.NextAttemptAtUtc, (DateTimeOffset?)null), ct);

    public Task<int> RequeueAsync(IReadOnlyCollection<long> ids, CancellationToken ct) =>
        Messages.Where(m => ids.Contains(m.Id)
                && (m.Status == InboxStatus.Dead || m.Status == InboxStatus.Expired || m.Status == InboxStatus.Skipped))
            .ExecuteUpdateAsync(set => set
                .SetProperty(m => m.Status, InboxStatus.Pending)
                .SetProperty(m => m.Attempts, 0)
                .SetProperty(m => m.NextAttemptAtUtc, (DateTimeOffset?)null)
                .SetProperty(m => m.ProcessedAtUtc, (DateTimeOffset?)null), ct);

    public Task<int> PurgeAsync(DateTimeOffset now, CancellationToken ct)
    {
        var processedBefore = (now - _options.ProcessedRetention).ToUniversalTime();
        var expiredBefore = (now - _options.ExpiredRetention).ToUniversalTime();
        var deadBefore = (now - _options.DeadRetention).ToUniversalTime();
        return Messages.Where(m =>
                ((m.Status == InboxStatus.Processed || m.Status == InboxStatus.Skipped) && m.ProcessedAtUtc < processedBefore)
                || (m.Status == InboxStatus.Expired && m.ProcessedAtUtc < expiredBefore)
                || (m.Status == InboxStatus.Dead && m.ProcessedAtUtc < deadBefore))
            .ExecuteDeleteAsync(ct);
    }

    public IExecutionStrategy CreateExecutionStrategy() => db.Database.CreateExecutionStrategy();

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct) => db.Database.BeginTransactionAsync(ct);

    public async Task<bool> LockAsync(bool wait, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The inbox lock lasts as long as a transaction, so it needs one.");

        // Advisory locks belong to one database, so every tenant database has its own inbox lock.
        if (wait)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended('aero.messaging.inbox', 0))", ct);
            return true;
        }
        var taken = await db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended('aero.messaging.inbox', 0)) AS \"Value\"")
            .ToListAsync(ct);
        return taken[0];
    }

    private async Task<bool> InsertAsync(string source, MessageEnvelope message, InboxStatus status, CancellationToken ct)
    {
        Validate(source, message);

        var payload = JsonSerializer.Serialize(message, JsonSerializerOptions.Web);
        var occurred = message.OccurredAtUtc.ToUniversalTime();
        var received = clock.GetUtcNow().ToUniversalTime();
        var processed = status == InboxStatus.Processed ? received : (DateTimeOffset?)null;
        var state = status.ToString();

        // The table is the one InboxMessageConfiguration maps.
        var inserted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messaging."InboxMessages"
                ("Source", "MessageId", "Type", "Version", "OrderingKey", "Payload", "OccurredAtUtc", "ReceivedAtUtc",
                 "Replay", "Status", "BlocksKey", "Attempts", "ProcessedAtUtc")
            VALUES ({source}, {message.MessageId}, {message.Type}, {message.Version}, {message.OrderingKey}, {payload}::jsonb,
                 {occurred}, {received}, {message.Replay}, {state}, FALSE, 0, {processed})
            ON CONFLICT ("Source", "MessageId") DO NOTHING
            """, ct);
        return inserted == 1;
    }

    private static void Validate(string source, MessageEnvelope message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(source.Length, InboxMessage.MaxSourceLength, nameof(source));
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Type);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(message.Type.Length, InboxMessage.MaxTypeLength, nameof(message));
        ArgumentException.ThrowIfNullOrWhiteSpace(message.OrderingKey);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(message.OrderingKey.Length, InboxMessage.MaxKeyLength, nameof(message));
        if (message.MessageId == Guid.Empty)
            throw new ArgumentException("A message needs an id.", nameof(message));
    }
}
