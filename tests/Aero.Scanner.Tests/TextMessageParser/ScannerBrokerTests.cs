using System.Text.Json;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>The consumer of the parser events against a real RabbitMQ and the real Scanner schema.</summary>
public partial class ScannerInboxTests
{
    private static RabbitMqConsumerOptions FastRetries() => new()
    {
        Prefetch = 1,
        GivenUpBeforeDown = int.MaxValue,
        RetryDelays = [TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(20)],
    };

    private sealed class Broker(IContainer container, IConnection connection, IChannel channel) : IAsyncDisposable
    {
        public IConnection Connection => connection;
        public IChannel Channel => channel;

        public static async Task<Broker> StartAsync()
        {
            var container = new ContainerBuilder("rabbitmq:4.4-management")
                .WithPortBinding(5672, assignRandomHostPort: true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
                .Build();
            await container.StartAsync(Ct);
            var factory = new ConnectionFactory { HostName = container.Hostname, Port = container.GetMappedPublicPort(5672) };
            var connection = await factory.CreateConnectionAsync(Ct);
            var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
            return new Broker(container, connection, channel);
        }

        public async Task PublishAsync(string tenantId, byte[] body, string? headerTenant = null)
        {
            var properties = new BasicProperties
            {
                Persistent = true,
                MessageId = Guid.NewGuid().ToString(),
                Headers = new Dictionary<string, object?> { [BaggageTopology.TenantHeader] = headerTenant ?? tenantId },
            };
            await channel.BasicPublishAsync(BaggageTopology.Exchange, BaggageTopology.RoutingKey(tenantId, MessageTypes.DepartureBaggage),
                mandatory: true, properties, body, Ct);
        }

        public Task PublishAsync(MessageEnvelope message) =>
            PublishAsync(message.TenantId, JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web));

        public async ValueTask DisposeAsync()
        {
            await channel.DisposeAsync();
            await connection.DisposeAsync();
            await container.DisposeAsync();
        }
    }

    private static async Task<BaggageMessageConsumer> ConsumeAsync(Broker broker, Host host, string tenantId, ITenantStore tenants)
    {
        var scopes = new TextMessageParserTenantScopes(host.Services.GetRequiredService<IServiceScopeFactory>(), tenants);
        var consumer = new BaggageMessageConsumer(tenantId, () => broker.Connection, scopes, NullLogger.Instance, FastRetries());
        await consumer.StartAsync(Ct);
        await consumer.ExecuteTask!; // the queue exists and is consumed from here on
        return consumer;
    }

    private static async Task UntilAsync(Func<Task<bool>> done)
    {
        for (var i = 0; i < 300; i++)
        {
            if (await done())
                return;
            await Task.Delay(100, Ct);
        }
        Assert.Fail("It did not happen in time.");
    }

    private static MessageEnvelope Sent(Aero.TextMessageParser.Contracts.Responses.ParsedMessageResponse bag, string tenantId = _tenant) => ParserEnvelopes.For(tenantId, bag);

    [Fact(DisplayName = "Consumer: events are stored in the order published, a repeat once; what can never be stored is dead-lettered and can be moved back")]
    public async Task Consumer_stores_in_order_and_dead_letters_the_unreadable()
    {
        await using var broker = await Broker.StartAsync();
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        using var consumer = await ConsumeAsync(broker, host, _tenant, host.Tenants);
        var queue = BaggageTopology.Queue(_tenant);
        var dead = RabbitMqConsumer.DeadLetterQueueOf(queue);

        await broker.PublishAsync(Sent(Bag(1)));
        await broker.PublishAsync(_tenant, "not json"u8.ToArray());
        // A message of another tenant in this queue, by its header and by its content.
        await broker.PublishAsync(_tenant, JsonSerializer.SerializeToUtf8Bytes(Sent(Bag(9), "OTHER"), JsonSerializerOptions.Web), headerTenant: "OTHER");
        await broker.PublishAsync(_tenant, JsonSerializer.SerializeToUtf8Bytes(Sent(Bag(9), "OTHER"), JsonSerializerOptions.Web));
        await broker.PublishAsync(Sent(Bag(8)) with { Version = 99 });
        // The database refuses the NUL character in this one.
        await broker.PublishAsync(Sent(Bag(7, tag: "022\0123")));
        await broker.PublishAsync(Sent(Bag(2, "BSMCHG", seat: "14C")));
        await broker.PublishAsync(Sent(Bag(1)));

        await UntilAsync(async () => (await host.RowsAsync()).Count == 2 && await broker.Channel.MessageCountAsync(queue, Ct) == 0);
        await UntilAsync(async () => await broker.Channel.MessageCountAsync(dead, Ct) == 5);

        await host.ProcessAsync();
        Assert.Equal([MessageIds.For(_tenant, MessageStreams.Departure, 1), MessageIds.For(_tenant, MessageStreams.Departure, 2)],
            (await host.RowsAsync()).Select(r => r.MessageId));
        Assert.Equal([TrackingEventType.BsmReceived, TrackingEventType.BsmChanged], await host.HistoryAsync());

        // An operator moves a dead message back, unchanged.
        var first = await broker.Channel.BasicGetAsync(dead, autoAck: true, Ct);
        Assert.NotNull(first);
        await broker.Channel.BasicPublishAsync(string.Empty, queue, mandatory: true, new BasicProperties(first.BasicProperties), first.Body, Ct);
        await UntilAsync(async () => await broker.Channel.MessageCountAsync(dead, Ct) == 5);
    }

    [Fact(DisplayName = "Consumer: while the tenant cannot be written the message is kept, in order, and not dead-lettered; another tenant goes on")]
    public async Task Consumer_keeps_messages_through_an_outage()
    {
        await using var broker = await Broker.StartAsync();
        await using var host = await HostAsync();
        var down = new Outage { Down = true };
        using var failing = await ConsumeAsync(broker, host, "ESB", down);
        using var consumer = await ConsumeAsync(broker, host, _tenant, host.Tenants);

        await broker.PublishAsync(Sent(Bag(50, tag: "0220999999"), "ESB"));
        // Many times the retries of one delivery.
        host.Tenants.FailingFinds = 12;
        foreach (var id in new long[] { 1, 2, 3 })
            await broker.PublishAsync(Sent(Bag(id, tag: $"022010000{id}")));

        await UntilAsync(async () => (await host.RowsAsync()).Count == 3);
        Assert.Equal([1L, 2, 3], (await host.RowsAsync()).Select(r => long.Parse(r.Payload.Split("\"id\": ")[^1].Split([',', '}'])[0])));
        await UntilAsync(() => Task.FromResult(down.Finds > 6));
        Assert.Equal(0u, await broker.Channel.MessageCountAsync(RabbitMqConsumer.DeadLetterQueueOf(BaggageTopology.Queue("ESB")), Ct));

        down.Down = false;
        await UntilAsync(async () => (await host.RowsAsync()).Count == 4);
    }

    /// <summary>A tenant catalog that cannot be reached until it is up again.</summary>
    private sealed class Outage : ITenantStore
    {
        private volatile bool _down;
        private int _finds;

        public bool Down { get => _down; set => _down = value; }
        public int Finds => Volatile.Read(ref _finds);

        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _finds);
            if (Down)
                throw new InvalidOperationException("catalog down");
            return Task.FromResult<TenantInfo?>(new TenantInfo(tenantId, tenantId, "LTAC", true,
                [new TenantInterfaceInfo(TenantInterfaceSettingConst.ScannerInterfaceCodeKey, []),
                    new TenantInterfaceInfo(TenantInterfaceSettingConst.TextParserInterfaceCodeKey, [])]));
        }

        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantInfo>>([]);

        public void Invalidate() { }
    }

    [Theory(DisplayName = "A broker message that is not a readable event of this tenant is refused")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"messageId":"9b2d7b52-0000-0000-0000-000000000001","type":"baggage.departure","version":1,"tenantId":"AYT","data":{}}""")]
    [InlineData("""{"messageId":"9b2d7b52-0000-0000-0000-000000000001","type":"flight.updated","version":1,"tenantId":"AYT","data":{"id":1}}""")]
    public void Unreadable_messages_are_refused(string body) =>
        Assert.Null(ParserEnvelopes.FromBroker(_tenant, System.Text.Encoding.UTF8.GetBytes(body)));

    [Fact(DisplayName = "A tenant receives parser messages only with both the text parser and the scanner interface")]
    public void Tenant_filter()
    {
        static TenantInfo Tenant(params string[] codes) => new("t", "t", "LTBA", true, [.. codes.Select(c => new TenantInterfaceInfo(c, []))]);
        Assert.True(TextMessageParserTenantScopes.IsEnabledFor(Tenant("SCANNER", "TEXTPARSER")));
        Assert.False(TextMessageParserTenantScopes.IsEnabledFor(Tenant("SCANNER")));
        Assert.False(TextMessageParserTenantScopes.IsEnabledFor(Tenant("TEXTPARSER", "FLIGHT")));
    }
}
