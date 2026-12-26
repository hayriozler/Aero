using Aero.Flight.Application.Datasets;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Contracts.Topology;
using Aero.Flight.Infrastructure.Messaging;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using System.Text;

namespace Aero.Flight.Tests;

// The request consumer and the reply publisher against a throw-away RabbitMQ (Docker), with a fixed processor.
[Trait("Kind", "RabbitMq")]
public class DatasetRequestConsumerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Processor : IDatasetRequestProcessor
    {
        public List<DatasetRequestInput> Seen { get; } = [];

        public Task<DatasetReplyMessage?> ProcessAsync(DatasetRequestInput input, CancellationToken ct)
        {
            Seen.Add(input);
            if (input.RequestId is null)
                return Task.FromResult<DatasetReplyMessage?>(null);
            var body = DatasetGzip.Compress("""{"status":"completed"}"""u8);
            return Task.FromResult<DatasetReplyMessage?>(new DatasetReplyMessage(
                RoutingKeys.Datasets.ReplyKey("fids", input.RequestId), body, input.RequestId, DatasetMessageTypes.Reply, "gzip",
                input.Tenant, DatasetNames.Flights, 24));
        }
    }

    [Fact(DisplayName = "A request is answered once on the reply exchange, to the key of the service and request, with the reply properties")]
    public async Task A_request_is_answered()
    {
        await using var rabbit = new ContainerBuilder("rabbitmq:4.4-management")
            .WithPortBinding(5672, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
            .Build();
        await rabbit.StartAsync(Ct);
        await using var connection = await new ConnectionFactory { HostName = rabbit.Hostname, Port = rabbit.GetMappedPublicPort(5672) }
            .CreateConnectionAsync(Ct);

        var processor = new Processor();
        using var consumer = new DatasetRequestConsumerService(connection, new RabbitMqMessageBus(connection), processor,
            NullLogger<DatasetRequestConsumerService>.Instance);
        await consumer.StartAsync(Ct);
        await consumer.ExecuteTask!;

        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        await channel.ExchangeDeclareAsync(ExchangeNames.DatasetReplies, ExchangeType.Topic, durable: true, cancellationToken: Ct);
        await channel.QueueDeclareAsync(QueueNames.AeroFidsDatasetReplies, durable: true, exclusive: false, autoDelete: false, cancellationToken: Ct);
        await channel.QueueBindAsync(QueueNames.AeroFidsDatasetReplies, ExchangeNames.DatasetReplies, RoutingKeys.Datasets.ReplyPatternFor("fids"), cancellationToken: Ct);

        var id = Guid.NewGuid().ToString();
        var request = new BasicProperties
        {
            MessageId = id,
            Persistent = true,
            Headers = new Dictionary<string, object?>
            {
                [MessageHeaders.Tenant] = "ltba",
                [MessageHeaders.RequestId] = id,
                [MessageHeaders.ReplyService] = "fids",
            },
        };
        await channel.BasicPublishAsync(ExchangeNames.DatasetRequests, RoutingKeys.Datasets.Requested, mandatory: false, request, "{}"u8.ToArray(), Ct);

        var reply = await WaitForAsync(channel, QueueNames.AeroFidsDatasetReplies);
        Assert.Equal($"fids.{id}", reply.RoutingKey);
        Assert.Equal("gzip", reply.BasicProperties.ContentEncoding);
        Assert.Equal(id, reply.BasicProperties.CorrelationId);
        Assert.Equal(DatasetMessageTypes.Reply, reply.BasicProperties.Type);
        Assert.Equal("300000", reply.BasicProperties.Expiration);
        Assert.Equal("ltba", Encoding.UTF8.GetString((byte[])reply.BasicProperties.Headers![MessageHeaders.Tenant]!));
        Assert.Equal("flights", Encoding.UTF8.GetString((byte[])reply.BasicProperties.Headers[MessageHeaders.Dataset]!));
        Assert.Equal(24, reply.BasicProperties.Headers[MessageHeaders.UncompressedBytes]);
        Assert.Equal("""{"status":"completed"}""", Encoding.UTF8.GetString(DatasetGzip.Decompress(reply.Body.Span)));
        var seen = Assert.Single(processor.Seen);
        Assert.Equal(("ltba", id, "fids"), (seen.Tenant, seen.RequestId, seen.Service));

        // No id in the headers: the processor gives no reply, so the request is dead-lettered, not answered.
        var bad = new BasicProperties { Headers = new Dictionary<string, object?> { [MessageHeaders.Tenant] = "ltba" } };
        await channel.BasicPublishAsync(ExchangeNames.DatasetRequests, RoutingKeys.Datasets.Requested, mandatory: false, bad, "{}"u8.ToArray(), Ct);
        var dead = await WaitForAsync(channel, RabbitMqConsumerDeadQueue);
        Assert.Equal("{}", Encoding.UTF8.GetString(dead.Body.Span));
        Assert.Null(await channel.BasicGetAsync(QueueNames.AeroFidsDatasetReplies, autoAck: true, Ct));
    }

    private static string RabbitMqConsumerDeadQueue => QueueNames.AeroFlightDatasetRequestQueue + ".dead";

    private static async Task<BasicGetResult> WaitForAsync(IChannel channel, string queue)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await channel.BasicGetAsync(queue, autoAck: true, Ct) is { } message)
                return message;
            await Task.Delay(100, Ct);
        }

        throw new TimeoutException($"Nothing arrived in {queue}.");
    }
}
