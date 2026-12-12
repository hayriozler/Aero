using Aero.TextMessageParser.Domain.ValueObjects;

namespace Aero.TextMessageParser.Domain;

public enum TextMessageStatus
{
    NotProcessed,
    Processing,
    Processed,
    Error
}

public static class TextMessageStatusStore
{
    public const string NotProcessed = "NOT_PROCESSED";
    public const string Processing = "PROCESSING";
    public const string Processed = "PROCESSED";
    public const string Error = "ERROR";

    public static string ToStored(TextMessageStatus status) => status switch
    {
        TextMessageStatus.NotProcessed => NotProcessed,
        TextMessageStatus.Processing => Processing,
        TextMessageStatus.Processed => Processed,
        TextMessageStatus.Error => Error,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static TextMessageStatus FromStored(string stored) => stored switch
    {
        NotProcessed => TextMessageStatus.NotProcessed,
        Processing => TextMessageStatus.Processing,
        Processed => TextMessageStatus.Processed,
        Error => TextMessageStatus.Error,
        _ => throw new ArgumentOutOfRangeException(nameof(stored), stored, null)
    };
}

/// <summary>
/// What became of the received text, independent of the queue state (<see cref="TextMessageStatus"/>): RECEIVED (stored, not parsed yet),
/// PARSED (parsed without errors), FAILED (parsed with errors, or processing failed), DUPLICATE (the same text was received again:
/// the answer to a resend, and legacy copies folded into a first occurrence; a resend never overwrites the status of the first copy).
/// </summary>
public static class TextMessageProcessingStatus
{
    public const string Received = "RECEIVED";
    public const string Parsed = "PARSED";
    public const string Failed = "FAILED";
    public const string Duplicate = "DUPLICATE";
}

public sealed class TextMessage
{
    private TextMessage() { }
    public long Id { get; internal set; }
    public MessageHeader Header { get; private set; } = default!;
    public MessageFooter Footer { get; private set; } = default!;
    public string Message { get; private set; } = string.Empty;
    public DateTime ReceivedAtUtc { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public bool Completed => Status is TextMessageStatus.Processed or TextMessageStatus.Error;
    public TextMessageStatus Status { get; private set; } = TextMessageStatus.NotProcessed;
    public DateTime? ProcessingStartedAt { get; private set; }
    public int AttemptCount { get; private set; }

    /// <summary>Who sent the message (the authenticated client). Duplicates are detected per sender.</summary>
    public string SenderKey { get; private set; } = string.Empty;
    /// <summary>The routing key (BSM, BSMCHG, BSMDEL, BPM, BUM, BCMFOM ...). Duplicates are detected per message type.</summary>
    public string MessageType { get; private set; } = string.Empty;
    /// <summary>SHA-256 (hex) of the normalised body, see <see cref="TextMessageHash"/>.</summary>
    public string TextHash { get; private set; } = string.Empty;
    /// <summary>How many times the same text was received again after the first time.</summary>
    public int DuplicateCount { get; private set; }
    /// <summary>
    /// 0 for the first row of a text from this sender and message type; one more each time the text comes back after the
    /// duplicate window and is stored as a new message.
    /// </summary>
    public int DedupSequence { get; private set; }
    public DateTime LastReceivedAt { get; private set; }

    /// <summary>RECEIVED, PARSED, FAILED or DUPLICATE, see <see cref="TextMessageProcessingStatus"/>.</summary>
    public string ProcessingStatus { get; private set; } = TextMessageProcessingStatus.Received;
    /// <summary>
    /// When the last event this message produced was acknowledged by the consumer. Set once by the consumed endpoints; a resend of
    /// the same text never touches it. Null while events are outstanding, and for a message that produced none.
    /// </summary>
    public DateTime? ConsumedAt { get; private set; }

    public static TextMessage Create(string textMessage, MessageHeader header, MessageFooter footer,
        string? senderKey = null, DateTime? receivedAtUtc = null)
    {
        var receivedAt = receivedAtUtc ?? DateTime.UtcNow;
        return new()
        {
            Message = textMessage,
            Header = header,
            Footer = footer,
            SenderKey = senderKey ?? string.Empty,
            MessageType = header.RoutingKey,
            TextHash = TextMessageHash.Compute(textMessage, header.Identifier),
            ReceivedAtUtc = receivedAt,
            LastReceivedAt = receivedAt
        };
    }

    public void FollowsEarlierText(int earlierSequence) => DedupSequence = earlierSequence + 1;

    public void RegisterDuplicate(DateTime receivedAtUtc)
    {
        DuplicateCount++;
        if (receivedAtUtc > LastReceivedAt)
            LastReceivedAt = receivedAtUtc;
    }

    public void MarkProcessed(DateTime processedAtUtc) => Complete(TextMessageStatus.Processed, processedAtUtc, TextMessageProcessingStatus.Parsed);

    public void MarkFailed(DateTime processedAtUtc) => Complete(TextMessageStatus.Error, processedAtUtc, TextMessageProcessingStatus.Failed);

    public bool TryRelease(int maxAttempts)
    {
        if (Status != TextMessageStatus.Processing)
            throw new InvalidOperationException(
                $"Text message {Id} is {Status}; only a claimed ({TextMessageStatus.Processing}) message can be released.");
        if (AttemptCount >= maxAttempts)
            return false;
        Status = TextMessageStatus.NotProcessed;
        ProcessingStartedAt = null;
        return true;
    }

    private void Complete(TextMessageStatus status, DateTime processedAtUtc, string processingStatus)
    {
        if (Status != TextMessageStatus.Processing)
            throw new InvalidOperationException(
                $"Text message {Id} is {Status}; only a claimed ({TextMessageStatus.Processing}) message can be completed.");
        Status = status;
        ProcessingStatus = processingStatus;
        ProcessedAtUtc = processedAtUtc;
    }
}
