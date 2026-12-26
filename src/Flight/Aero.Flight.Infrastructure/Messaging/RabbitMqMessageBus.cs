using Aero.Flight.Application.Messaging;
using Aero.Shared.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;

namespace Aero.Flight.Infrastructure.Messaging;

internal sealed class RabbitMqMessageBus(IConnection connection, ILogger<RabbitMqMessageBus>? logger = null) : IMessageBus
{
    public async Task<IMessagePublisher> CreatePublisherAsync(CancellationToken ct)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        return new RabbitMqPublisher(channel, logger ?? NullLogger<RabbitMqMessageBus>.Instance);
    }

    private sealed class RabbitMqPublisher(IChannel channel, ILogger logger) : IMessagePublisher
    {
        public async Task DeclareExchangeAsync(string exchange, CancellationToken ct) =>
            await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        public async Task PublishAsync(string exchange, string routingKey, ReadOnlyMemory<byte> body, Guid messageId,
            IReadOnlyDictionary<string, object?>? headers, CancellationToken ct, MessageOptions? options = null)
        {
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                Persistent = true,
                MessageId = messageId.ToString(),
                Headers = headers is null ? null : new Dictionary<string, object?>(headers),
                ContentEncoding = options?.ContentEncoding,
                CorrelationId = options?.CorrelationId,
                Type = options?.Type,
                Expiration = options?.Expiration is { } ttl ? ((long)ttl.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            };
            await channel.BasicPublishAsync(exchange, routingKey, mandatory: false, properties, body, cancellationToken: ct);
            BusTraffic.Sent(logger, exchange, routingKey, properties.Type, properties.MessageId, properties.ContentEncoding, body, properties.Headers);
        }

        public ValueTask DisposeAsync() => channel.DisposeAsync();
    }
}
