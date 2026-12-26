namespace Aero.Flight.Application.Messaging;

public interface IMessagePublisher : IAsyncDisposable
{
    Task DeclareExchangeAsync(string exchange, CancellationToken ct);

    Task PublishAsync(string exchange, string routingKey, ReadOnlyMemory<byte> body, Guid messageId,
        IReadOnlyDictionary<string, object?>? headers, CancellationToken ct, MessageOptions? options = null);
}

// Wraps RabbitMQ.Client so application/infrastructure code never calls IConnection/IChannel directly.
public interface IMessageBus
{
    // One publisher per unit of work (e.g. one Quartz firing) — RabbitMQ channels aren't safe for unbounded concurrent use.
    Task<IMessagePublisher> CreatePublisherAsync(CancellationToken ct);
}

// What a publisher sets besides the default JSON, persistent message.
public sealed record MessageOptions(string? ContentEncoding = null, string? CorrelationId = null, string? Type = null, TimeSpan? Expiration = null);
