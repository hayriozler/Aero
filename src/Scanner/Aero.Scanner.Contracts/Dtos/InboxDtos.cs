namespace Aero.Scanner.Contracts.Dtos;

/// <summary>How many inbox messages have one status, and since when the oldest of them has been in the inbox.</summary>
public sealed record InboxStatusDto(string Status, int Count, DateTimeOffset? OldestReceivedAtUtc, long? OldestAgeSeconds);

/// <summary>Every status, also those without a message.</summary>
public sealed record InboxSummaryDto(IReadOnlyList<InboxStatusDto> Statuses);

/// <summary>One inbox message without its content.</summary>
/// <param name="Id">The number to requeue it by.</param>
/// <param name="Source">Who delivered it: the parser or the flight system.</param>
/// <param name="MessageId">The id it was delivered with.</param>
/// <param name="Type">The kind of message.</param>
/// <param name="Version">Version of the content.</param>
/// <param name="OrderingKey">Messages with the same key are handled in the order they were received.</param>
/// <param name="OccurredAtUtc">When the sender says it happened.</param>
/// <param name="ReceivedAtUtc">When it came into the inbox.</param>
/// <param name="Replay">History sent again.</param>
/// <param name="Status">Its handling state.</param>
/// <param name="WaitingFor">The flight or bag tag it waits for.</param>
/// <param name="BlocksKey">Later messages of its key are held back.</param>
/// <param name="Attempts">Failed attempts.</param>
/// <param name="NextAttemptAtUtc">When it is tried again at the latest.</param>
/// <param name="ProcessedAtUtc">When it reached a final state.</param>
/// <param name="Error">The exception types of the last failure, or why nothing can read the message. No message text.</param>
/// <param name="LaterMessagesApplied">
/// A message received after this one, with the same ordering key, has been applied: requeueing this one applies older data
/// after newer.
/// </param>
public sealed record InboxMessageDto(
    long Id, string Source, Guid MessageId, string Type, int Version, string OrderingKey, DateTimeOffset OccurredAtUtc,
    DateTimeOffset ReceivedAtUtc, bool Replay, string Status, string? WaitingFor, bool BlocksKey, int Attempts,
    DateTimeOffset? NextAttemptAtUtc, DateTimeOffset? ProcessedAtUtc, string? Error, bool LaterMessagesApplied);

/// <param name="Id">The message.</param>
/// <param name="Type">The inbox type: a bag event or a flight update.</param>
/// <param name="MessageType">Of a bag event: BSM, BSMCHG, BSMDEL or BUM, null when it cannot be told. Null for a flight update.</param>
/// <param name="LaterMessagesApplied">As on <see cref="InboxMessageDto"/>; false does not mean that requeueing is safe.</param>
public sealed record InboxUnconfirmedDto(long Id, string Type, string? MessageType, bool LaterMessagesApplied);

/// <summary>A requeue that was refused because it was not confirmed. Nothing was requeued.</summary>
/// <param name="Message">Why it has to be confirmed, and how.</param>
/// <param name="NeedsConfirmation">The messages of the request that need it.</param>
public sealed record InboxConfirmationRequiredDto(string Message, IReadOnlyList<InboxUnconfirmedDto> NeedsConfirmation);

/// <param name="Requeued">The ids that are pending again.</param>
/// <param name="NotRequeued">The ids that are unknown, or not dead or expired.</param>
public sealed record InboxRequeueResultDto(IReadOnlyList<long> Requeued, IReadOnlyList<long> NotRequeued);
