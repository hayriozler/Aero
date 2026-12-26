using Aero.Flight.Application.Datasets;
using Aero.Flight.Application.Messaging;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Aero.Flight.Infrastructure.Messaging;

// Not the inbox: a request is answered at once and nothing is stored.
internal sealed class DatasetRequestConsumerService(
    IConnection connection, IMessageBus bus, IDatasetRequestProcessor processor, ILogger<DatasetRequestConsumerService> logger)
    : RabbitMqConsumer(new QueueBinding(QueueNames.AeroFlightDatasetRequestQueue, ExchangeNames.DatasetRequests, RoutingKeys.Datasets.Requested), logger)
{
    protected override Task<IConnection?> ConnectAsync(CancellationToken ct) => Task.FromResult<IConnection?>(connection);

    protected override async Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct)
    {
        var headers = message.Headers;
        var input = new DatasetRequestInput(message.TenantId, message.Body,
            headers?.GetValueOrDefault(MessageHeaders.RequestId), headers?.GetValueOrDefault(MessageHeaders.ReplyService));

        var reply = await processor.ProcessAsync(input, ct);
        if (reply is null)
            return false;

        await using var publisher = await bus.CreatePublisherAsync(ct);
        await publisher.DeclareExchangeAsync(ExchangeNames.DatasetReplies, ct);
        await publisher.PublishAsync(ExchangeNames.DatasetReplies, reply.RoutingKey, reply.Body, Guid.NewGuid(),
            new Dictionary<string, object?>
            {
                [MessageHeaders.Tenant] = reply.Tenant,
                [MessageHeaders.Dataset] = reply.Dataset,
                [MessageHeaders.UncompressedBytes] = reply.UncompressedBytes,
            },
            ct, new MessageOptions(reply.ContentEncoding, reply.RequestId, reply.Type, DatasetLimits.ReplyTtl));

        logger.LogInformation("Answered dataset request {RequestId} of tenant {Tenant} with {Type}, {Bytes} bytes.",
            reply.RequestId, reply.Tenant, reply.Type, reply.Body.Length);
        return true;
    }
}
