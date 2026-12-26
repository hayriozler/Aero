namespace Aero.Shared.Messaging.Infrastructure.RabbitMq;

/// <summary>A durable queue and the routing keys that bind it to its topic exchange.</summary>
public sealed record QueueBinding(string Queue, string Exchange, params IReadOnlyList<string> RoutingKeys)
{
    /// <summary>Arguments the queue is declared with. A queue a broker already has cannot be given others.</summary>
    public IReadOnlyDictionary<string, object?>? Arguments { get; init; }
}

/// <summary>A message of a tenant. The id is that of the publisher, the same for every delivery of the message.</summary>
public sealed record ConsumedMessage(string TenantId, string RoutingKey, ReadOnlyMemory<byte> Body, Guid MessageId,
    IReadOnlyDictionary<string, string>? Headers = null);

public sealed class RabbitMqConsumerOptions
{
    /// <summary>The waits before the further attempts at a failing message; after the last it is dead-lettered.</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)];

    /// <summary>After this many messages of a tenant given up in a row, its messages are dead-lettered untried.</summary>
    public int GivenUpBeforeDown { get; init; } = 3;

    /// <summary>How often a message of such a tenant is tried nevertheless, to see whether it works again.</summary>
    public TimeSpan TrialEvery { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The unacknowledged messages the consumer holds, over all tenants.</summary>
    public ushort Prefetch { get; init; } = 500;

    public TimeSpan ConnectRetry { get; init; } = TimeSpan.FromSeconds(30);
}
