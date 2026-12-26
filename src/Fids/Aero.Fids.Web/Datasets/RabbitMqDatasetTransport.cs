using Aero.Fids.Application.Datasets;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Messaging;
using RabbitMQ.Client;
using System.Globalization;

namespace Aero.Fids.Web.Datasets;

/// <summary>
/// Publishes dataset requests. Before the first one it declares the reply exchange and the FIDS reply queue (bound with "fids.*"), so that no reply
/// is dropped by the broker, and the request exchange, queue and binding with the same declaration as Flight's consumer (durable, no arguments), so that a request sent
/// before Flight has started waits in the queue instead of being dropped as unroutable. A request that no Flight reads within 2 minutes expires.
/// </summary>
internal sealed class RabbitMqDatasetTransport(IConnection connection, ILogger<RabbitMqDatasetTransport>? logger = null) : IDatasetTransport
{
    private readonly SemaphoreSlim _declareLock = new(1, 1);
    private bool _declared;

    public async Task SendAsync(string tenantId, Guid requestId, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await EnsureDeclaredAsync(channel, ct);

        var id = requestId.ToString();
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = id,
            Persistent = true,
            Expiration = ((long)DatasetLimits.RequestTtl.TotalMilliseconds).ToString(CultureInfo.InvariantCulture),
            Headers = new Dictionary<string, object?>
            {
                [MessageHeaders.Tenant] = tenantId,
                [MessageHeaders.RequestId] = id,
                [MessageHeaders.ReplyService] = DatasetServices.Fids,
            },
        };
        await channel.BasicPublishAsync(ExchangeNames.DatasetRequests, RoutingKeys.Datasets.Requested, mandatory: false, properties, body, ct);
        if (logger is not null)
            BusTraffic.Sent(logger, ExchangeNames.DatasetRequests, RoutingKeys.Datasets.Requested, properties.Type, id, properties.ContentEncoding, body, properties.Headers);
    }

    private static async Task DeclareReplyQueueAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(ExchangeNames.DatasetReplies, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync(QueueNames.AeroFidsDatasetReplies, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(QueueNames.AeroFidsDatasetReplies, ExchangeNames.DatasetReplies,
            RoutingKeys.Datasets.ReplyPatternFor(DatasetServices.Fids), cancellationToken: ct);
    }

    private async Task EnsureDeclaredAsync(IChannel channel, CancellationToken ct)
    {
        if (_declared)
            return;

        await _declareLock.WaitAsync(ct);
        try
        {
            if (_declared)
                return;
            await DeclareReplyQueueAsync(channel, ct);
            await channel.ExchangeDeclareAsync(ExchangeNames.DatasetRequests, ExchangeType.Topic, durable: true, cancellationToken: ct);
            await channel.QueueDeclareAsync(QueueNames.AeroFlightDatasetRequestQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await channel.QueueBindAsync(QueueNames.AeroFlightDatasetRequestQueue, ExchangeNames.DatasetRequests, RoutingKeys.Datasets.Requested, cancellationToken: ct);
            _declared = true;
        }
        finally
        {
            _declareLock.Release();
        }
    }
}
