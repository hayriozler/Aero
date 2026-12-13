using Aero.Flight.Application.Messaging;
using RabbitMQ.Client;

namespace Aero.Flight.Infrastructure.Messaging;

internal sealed class RabbitMqMessageBus(IConnection connection) : IMessageBus
{
    public async Task<IMessagePublisher> CreatePublisherAsync(CancellationToken ct)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        return new RabbitMqPublisher(channel);
    }

    public async Task DeclareSinkAsync(string queue, string exchange, string routingKeyPattern, int? maxQueueLength, CancellationToken ct)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        var arguments = maxQueueLength is { } max
            ? new Dictionary<string, object?> { ["x-max-length"] = max }
            : null;
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: ct);
        await channel.QueueBindAsync(queue, exchange, routingKeyPattern, cancellationToken: ct);
    }

    private sealed class RabbitMqPublisher(IChannel channel) : IMessagePublisher
    {
        public async Task DeclareExchangeAsync(string exchange, CancellationToken ct) =>
            await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        public async Task PublishAsync(string exchange, string routingKey, ReadOnlyMemory<byte> body, Guid messageId,
            IReadOnlyDictionary<string, object?>? headers, CancellationToken ct)
        {
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                Persistent = true,
                MessageId = messageId.ToString(),
                Headers = headers is null ? null : new Dictionary<string, object?>(headers),
            };
            await channel.BasicPublishAsync(exchange, routingKey, mandatory: false, properties, body, cancellationToken: ct);
        }

        public ValueTask DisposeAsync() => channel.DisposeAsync();
    }
}
