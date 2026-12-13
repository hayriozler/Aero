namespace Aero.Shared.Messaging;

/// <summary>One received message and how far its handling got. Unique on (<see cref="Source"/>, <see cref="MessageId"/>).</summary>
public sealed class InboxMessage
{
    public const int MaxSourceLength = 100;
    public const int MaxTypeLength = 100;
    public const int MaxKeyLength = 200;
    public const int MaxErrorLength = 2000;

    public long Id { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public Guid MessageId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public int Version { get; private set; }
    public string OrderingKey { get; private set; } = string.Empty;
    /// <summary>The whole <see cref="Contracts.Messaging.MessageEnvelope"/> as JSON.</summary>
    public string Payload { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public DateTimeOffset ReceivedAtUtc { get; private set; }
    public bool Replay { get; private set; }
    public InboxStatus Status { get; private set; }
    public string? WaitingFor { get; private set; }
    /// <summary>Only of meaning while waiting: later messages of the same ordering key are held back.</summary>
    public bool BlocksKey { get; private set; }
    /// <summary>Failed attempts.</summary>
    public int Attempts { get; private set; }
    public DateTimeOffset? NextAttemptAtUtc { get; private set; }
    /// <summary>When the message reached a final state.</summary>
    public DateTimeOffset? ProcessedAtUtc { get; private set; }
    public string? LastError { get; private set; }

    private InboxMessage() { }

    public void MarkProcessed(DateTimeOffset at) => Close(InboxStatus.Processed, at, error: null);

    public void MarkSkipped(DateTimeOffset at) => Close(InboxStatus.Skipped, at, error: null);

    public void MarkExpired(DateTimeOffset at) => Close(InboxStatus.Expired, at, LastError);

    public void MarkDead(string error, DateTimeOffset at) => Close(InboxStatus.Dead, at, Truncate(error));

    public void MarkWaiting(string key, bool blocksOrderingKey, DateTimeOffset retryAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, MaxKeyLength, nameof(key));
        Status = InboxStatus.Waiting;
        WaitingFor = key;
        BlocksKey = blocksOrderingKey;
        NextAttemptAtUtc = retryAt;
        ProcessedAtUtc = null;
        LastError = null;
    }

    /// <summary>Counts a failed attempt. The message is dead after <paramref name="maxAttempts"/> of them.</summary>
    public void MarkFailed(string error, DateTimeOffset at, DateTimeOffset retryAt, int maxAttempts)
    {
        Attempts++;
        if (Attempts >= maxAttempts)
        {
            MarkDead(error, at);
            return;
        }

        // A message that waited without blocking its key must stay that way: what it waits for may be behind it in the same key.
        if (Status != InboxStatus.Waiting || BlocksKey)
        {
            Status = InboxStatus.Pending;
            WaitingFor = null;
            BlocksKey = false;
        }
        NextAttemptAtUtc = retryAt;
        LastError = Truncate(error);
    }

    private void Close(InboxStatus status, DateTimeOffset at, string? error)
    {
        Status = status;
        WaitingFor = null;
        BlocksKey = false;
        NextAttemptAtUtc = null;
        ProcessedAtUtc = at;
        LastError = error;
    }

    private static string Truncate(string error) => error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
}
