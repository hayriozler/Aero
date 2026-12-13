using Aero.Shared.Contracts.Messaging;

namespace Aero.TextMessageParser.Application.Publishing;

/// <summary>Hands parsed events to the message broker. Implemented in Infrastructure.</summary>
public interface IParsedEventPublisher
{
    /// <summary>False when no broker is configured; the events then stay in the database.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Returns only when the broker has confirmed that it stored the message in a queue. It throws when the broker cannot be
    /// reached, refuses it or has no queue for it.
    /// </summary>
    Task PublishAsync(MessageEnvelope message, CancellationToken ct);
}
