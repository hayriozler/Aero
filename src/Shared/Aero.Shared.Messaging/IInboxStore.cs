using Aero.Shared.Contracts.Messaging;
using Microsoft.EntityFrameworkCore.Storage;

namespace Aero.Shared.Messaging;

/// <summary>The inbox table of the tenant database of the current scope. It shares that scope's DbContext and transaction.</summary>
public interface IInboxStore
{
    /// <summary>Stores a message to be handled. False when this source has delivered this message id before.</summary>
    Task<bool> AcceptAsync(string source, MessageEnvelope message, CancellationToken ct);

    /// <summary>
    /// Records, as processed, a message the caller handles itself. Call it in the transaction of that work, before doing it:
    /// false means it was done before (and a concurrent repeat waits here until the first one has finished).
    /// </summary>
    Task<bool> AcceptProcessedAsync(string source, MessageEnvelope message, CancellationToken ct);

    /// <summary>
    /// The oldest open message that is due and not held back. An earlier message of its ordering key that is pending, or
    /// waiting and blocking, holds it back.
    /// </summary>
    Task<InboxMessage?> NextEligibleAsync(DateTimeOffset now, CancellationToken ct);

    Task<InboxMessage?> FindAsync(long id, CancellationToken ct);

    /// <summary>Writes the handling state of a message that <see cref="NextEligibleAsync"/> or <see cref="FindAsync"/> returned.</summary>
    Task SaveStateAsync(InboxMessage message, CancellationToken ct);

    /// <summary>Makes the messages waiting for <paramref name="key"/> due at once; returns how many.</summary>
    Task<int> WakeAsync(string key, CancellationToken ct);

    /// <summary>As <see cref="WakeAsync(string, CancellationToken)"/>, for several keys in one statement.</summary>
    Task<int> WakeAsync(IReadOnlyCollection<string> keys, CancellationToken ct);

    /// <summary>Puts skipped, dead or expired messages back with no attempts counted; returns how many.</summary>
    Task<int> RequeueAsync(IReadOnlyCollection<long> ids, CancellationToken ct);

    /// <summary>Deletes the messages that are older than their retention (<see cref="InboxOptions"/>); returns how many.</summary>
    Task<int> PurgeAsync(DateTimeOffset now, CancellationToken ct);

    IExecutionStrategy CreateExecutionStrategy();

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct);

    /// <summary>
    /// The lock of the inbox of this database, held to the end of the current transaction. It keeps two processors from
    /// handling at the same time. False when <paramref name="wait"/> is false and somebody else has it.
    /// </summary>
    Task<bool> LockAsync(bool wait, CancellationToken ct);
}
