using System.Text.Json;

namespace Aero.Shared.Contracts.Messaging;

/// <summary>
/// The one shape every message between services has, whatever carries it (pull feed, broker, device).
/// A handler sees only this. It is serialized with <see cref="JsonSerializerOptions.Web"/>.
/// </summary>
/// <param name="MessageId">The same for a resend or a replay of the same fact; the receiver stores it once per source.</param>
/// <param name="Type">One of <see cref="MessageTypes"/>.</param>
/// <param name="Version">Version of <paramref name="Data"/>; only a breaking change raises it.</param>
/// <param name="TenantId">The tenant the message belongs to.</param>
/// <param name="OccurredAtUtc">When the fact happened, or was first recorded by its sender.</param>
/// <param name="OrderingKey">Messages with the same key are handled in the order they were received.</param>
/// <param name="CorrelationId">Ties messages of one conversation together.</param>
/// <param name="CausationId">The message this one is a consequence of.</param>
/// <param name="Replay">True when history is sent again; a receiver must not notify anyone because of it.</param>
/// <param name="Data">The content, by <paramref name="Type"/> and <paramref name="Version"/>.</param>
public sealed record MessageEnvelope(
    Guid MessageId,
    string Type,
    int Version,
    string TenantId,
    DateTimeOffset OccurredAtUtc,
    string OrderingKey,
    Guid? CorrelationId,
    Guid? CausationId,
    bool Replay,
    JsonElement Data);
