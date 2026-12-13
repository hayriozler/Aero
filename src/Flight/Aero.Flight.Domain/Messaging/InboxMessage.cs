namespace Aero.Flight.Domain.Messaging;

public sealed class InboxMessage
{
    public const int LastErrorMaxLength = 1000;

    public long Id { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public string MessageType { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    private InboxMessage() { }

    private InboxMessage(string source, string messageType, string payload, DateTimeOffset receivedAt)
    {
        Source = source;
        MessageType = messageType;
        Payload = payload;
        ReceivedAt = receivedAt;
    }

    public static InboxMessage Create(string source, string messageType, string payload, DateTimeOffset receivedAt)
        => new(source, messageType, payload, receivedAt);

    public void MarkProcessed(DateTimeOffset at) => ProcessedAt = at;

    // ProcessedAt is set here too — a failed message is still "processed" in the sense that it
    // won't be picked up again by the unprocessed-scan (ProcessedAt IS NULL); otherwise a
    // permanently-unmatchable message (bad flight number, stale data) gets retried forever.
    public void MarkFailed(string error, DateTimeOffset at)
    {
        RecordError(error);
        ProcessedAt = at;
    }

    // A failure that may not happen again: the message stays pending for the next run.
    public void MarkForRetry(string error)
    {
        RecordError(error);
        ProcessedAt = null;
    }

    private void RecordError(string error)
    {
        Attempts++;
        // A longer text cannot be stored, and the failed save would leave the whole batch pending.
        LastError = error.Length > LastErrorMaxLength ? error[..LastErrorMaxLength] : error;
    }
}
