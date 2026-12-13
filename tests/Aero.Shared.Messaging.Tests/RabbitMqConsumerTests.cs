using System.Collections.Concurrent;
using System.Text;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;

namespace Aero.Shared.Messaging.Tests;

/// <summary>One throw-away RabbitMQ container; every test has its own queue. Tests skip themselves without Docker.</summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private IContainer? _container;
    private IConnection? _connection;
    private string? _unavailable;

    public async ValueTask InitializeAsync()
    {
        try
        {
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
            _container = new ContainerBuilder("rabbitmq:4.4-management")
                .WithPortBinding(5672, assignRandomHostPort: true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
                .Build();
            await _container.StartAsync();
            var factory = new ConnectionFactory { HostName = _container.Hostname, Port = _container.GetMappedPublicPort(5672) };
            _connection = await factory.CreateConnectionAsync();
        }
        catch (Exception ex)
        {
            _unavailable = "RabbitMQ container could not be started (is Docker running?): " + ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    public IConnection Connection
    {
        get
        {
            Assert.SkipWhen(_unavailable is not null, _unavailable ?? string.Empty);
            return _connection!;
        }
    }
}

/// <summary>The shared consumer against a real RabbitMQ.</summary>
[Trait("Kind", "RabbitMq")]
public class RabbitMqConsumerTests(RabbitMqFixture rabbit) : IClassFixture<RabbitMqFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RabbitMqConsumerOptions Fast(int givenUpBeforeDown = 100) => new()
    {
        RetryDelays = [TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50)],
        GivenUpBeforeDown = givenUpBeforeDown,
        TrialEvery = TimeSpan.FromMinutes(5),
    };

    private sealed class Consumer(IConnection connection, string queue, Func<ConsumedMessage, Task<bool>> handle, RabbitMqConsumerOptions? options = null)
        : RabbitMqConsumer(new QueueBinding(queue, queue + ".exchange", "#"), NullLogger.Instance, options ?? Fast())
    {
        public ConcurrentQueue<(ConsumedMessage Message, string Body)> Handled { get; } = new();

        protected override Task<IConnection?> ConnectAsync(CancellationToken ct) => Task.FromResult<IConnection?>(connection);

        protected override async Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct)
        {
            Handled.Enqueue((message, Encoding.UTF8.GetString(message.Body.Span)));
            return await handle(message);
        }

        public async Task StartedAsync()
        {
            await StartAsync(Ct);
            await ExecuteTask!;
        }

        public IEnumerable<string> Bodies => Handled.Select(h => h.Body);
    }

    private static Func<ConsumedMessage, Task<bool>> Succeed => _ => Task.FromResult(true);

    private static bool Is(ConsumedMessage message, string body) => Encoding.UTF8.GetString(message.Body.Span) == body;

    private async Task PublishAsync(string exchange, string routingKey, string body, string? tenant, string? messageId = null)
    {
        await using var channel = await rabbit.Connection.CreateChannelAsync(cancellationToken: Ct);
        var properties = new BasicProperties { Persistent = true, MessageId = messageId };
        if (tenant is not null)
            properties.Headers = new Dictionary<string, object?> { [RabbitMqConsumer.TenantHeader] = tenant };
        await channel.BasicPublishAsync(exchange, routingKey, mandatory: false, properties, Encoding.UTF8.GetBytes(body), Ct);
    }

    private Task SendAsync(string queue, string body, string? tenant, string? messageId = null) =>
        PublishAsync(queue + ".exchange", "a.key", body, tenant, messageId);

    private async Task<List<BasicGetResult>> TakeDeadAsync(string queue, int count)
    {
        await using var channel = await rabbit.Connection.CreateChannelAsync(cancellationToken: Ct);
        var taken = new List<BasicGetResult>();
        for (var i = 0; i < 200 && taken.Count < count; i++)
        {
            if (await channel.BasicGetAsync(RabbitMqConsumer.DeadLetterQueueOf(queue), autoAck: true, Ct) is { } result)
                taken.Add(result);
            else
                await Task.Delay(50, Ct);
        }

        return taken;
    }

    private async Task<uint> CountAsync(string queue)
    {
        await using var channel = await rabbit.Connection.CreateChannelAsync(cancellationToken: Ct);
        return await channel.MessageCountAsync(queue, Ct);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(50, Ct);
        Assert.True(condition(), "Timed out.");
    }

    private static string Text(object? header) => Encoding.UTF8.GetString((byte[])header!);

    [Fact(DisplayName = "A broker that has the queue from before, with a backlog, needs no change")]
    public async Task Existing_queue_and_backlog()
    {
        const string queue = "upgrade";
        // As the consumers before this one declared them.
        await using (var channel = await rabbit.Connection.CreateChannelAsync(cancellationToken: Ct))
        {
            await channel.ExchangeDeclareAsync(queue + ".exchange", ExchangeType.Topic, durable: true, cancellationToken: Ct);
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Ct);
            await channel.QueueBindAsync(queue, queue + ".exchange", "#", cancellationToken: Ct);
        }

        await SendAsync(queue, "1", "A");
        await SendAsync(queue, "2", "A");
        using var consumer = new Consumer(rabbit.Connection, queue, Succeed);
        await consumer.StartedAsync();
        await UntilAsync(() => consumer.Handled.Count == 2);
        await consumer.StopAsync(Ct);

        Assert.Equal(["1", "2"], consumer.Bodies);
        Assert.Equal(0u, await CountAsync(queue));
        Assert.Equal(0u, await CountAsync(RabbitMqConsumer.DeadLetterQueueOf(queue)));
    }

    [Fact(DisplayName = "A failing message is tried a bounded number of times, keeps its id and is then dead-lettered")]
    public async Task Bounded_retries_then_dead_letter()
    {
        const string queue = "retries";
        var id = Guid.NewGuid();
        using var consumer = new Consumer(rabbit.Connection, queue,
            m => Is(m, "poison") ? throw new InvalidOperationException("secret payload") : Task.FromResult(true));
        await consumer.StartedAsync();
        await SendAsync(queue, "poison", "A", id.ToString());
        await SendAsync(queue, "good", "A");

        var dead = Assert.Single(await TakeDeadAsync(queue, 1));
        await UntilAsync(() => consumer.Handled.Count == 4);
        await consumer.StopAsync(Ct);

        Assert.Equal(["poison", "poison", "poison", "good"], consumer.Bodies);
        Assert.All(consumer.Handled.Take(3), h => Assert.Equal(id, h.Message.MessageId));
        Assert.Equal("poison", Encoding.UTF8.GetString(dead.Body.Span));
        Assert.Equal(id.ToString(), dead.BasicProperties.MessageId);
        var headers = dead.BasicProperties.Headers!;
        Assert.Equal(("A", "a.key", "InvalidOperationException", 3),
            (Text(headers[RabbitMqConsumer.TenantHeader]), Text(headers[RabbitMqConsumer.OriginalRoutingKeyHeader]),
                Text(headers[RabbitMqConsumer.ErrorHeader]), (int)headers[RabbitMqConsumer.AttemptsHeader]!));
        Assert.Equal(0u, await CountAsync(queue));
    }

    [Fact(DisplayName = "A message without a publisher id has one id for all its attempts")]
    public async Task Id_without_a_publisher_id()
    {
        const string queue = "noid";
        using var consumer = new Consumer(rabbit.Connection, queue, _ => throw new InvalidOperationException());
        await consumer.StartedAsync();
        await SendAsync(queue, "1", "A");

        var dead = Assert.Single(await TakeDeadAsync(queue, 1));
        await consumer.StopAsync(Ct);

        var id = Assert.Single(consumer.Handled.Select(h => h.Message.MessageId).Distinct());
        Assert.Equal(id.ToString(), dead.BasicProperties.MessageId);
    }

    [Fact(DisplayName = "A tenant whose messages fail does not hold up the others, and keeps its own order")]
    public async Task Failing_tenant_does_not_block_others()
    {
        const string queue = "isolation";
        var broken = true;
        using var consumer = new Consumer(rabbit.Connection, queue,
            m => m.TenantId == "A" && Volatile.Read(ref broken) ? throw new TimeoutException() : Task.FromResult(true),
            new RabbitMqConsumerOptions { RetryDelays = Enumerable.Repeat(TimeSpan.FromMilliseconds(100), 1000).ToList() });
        await consumer.StartedAsync();
        await SendAsync(queue, "a1", "A");
        await SendAsync(queue, "a2", "A");
        await SendAsync(queue, "b1", "B");
        await SendAsync(queue, "b2", "B");

        await UntilAsync(() => consumer.Bodies.Contains("b2"));
        Assert.DoesNotContain("a2", consumer.Bodies);
        Volatile.Write(ref broken, false);
        await UntilAsync(() => consumer.Bodies.Contains("a2"));
        await consumer.StopAsync(Ct);

        Assert.Equal("a2", consumer.Bodies.Last());
        Assert.Equal(0u, await CountAsync(queue));
    }

    [Fact(DisplayName = "After several messages of a tenant given up in a row, its further ones are dead-lettered untried")]
    public async Task Failing_tenant_is_drained()
    {
        const string queue = "down";
        using var consumer = new Consumer(rabbit.Connection, queue,
            m => m.TenantId == "A" ? throw new TimeoutException() : Task.FromResult(true), Fast(givenUpBeforeDown: 2));
        await consumer.StartedAsync();
        foreach (var body in new[] { "a1", "a2", "a3", "a4" })
            await SendAsync(queue, body, "A");

        var dead = await TakeDeadAsync(queue, 4);
        await consumer.StopAsync(Ct);

        Assert.Equal(["a1", "a2", "a3", "a4"], dead.Select(d => Encoding.UTF8.GetString(d.Body.Span)));
        // a1 has all attempts, a2 one, the rest none.
        Assert.Equal(["a1", "a1", "a1", "a2"], consumer.Bodies);
    }

    [Fact(DisplayName = "A message with no tenant, and one the handler refuses, are dead-lettered at once")]
    public async Task No_tenant_and_refused()
    {
        const string queue = "refused";
        using var consumer = new Consumer(rabbit.Connection, queue, _ => Task.FromResult(false));
        await consumer.StartedAsync();
        await SendAsync(queue, "nobody", tenant: null);
        await SendAsync(queue, "unknown", "X");

        var dead = await TakeDeadAsync(queue, 2);
        await consumer.StopAsync(Ct);

        Assert.Equal(["nobody", "unknown"], dead.Select(d => Encoding.UTF8.GetString(d.Body.Span)).Order());
        Assert.Equal(["unknown"], consumer.Bodies);
    }

    [Fact(DisplayName = "A dead-lettered message moved back to its queue has its routing key and id again")]
    public async Task Moved_back()
    {
        const string queue = "redrive";
        var broken = true;
        using var consumer = new Consumer(rabbit.Connection, queue,
            _ => Volatile.Read(ref broken) ? throw new TimeoutException() : Task.FromResult(true));
        await consumer.StartedAsync();
        await SendAsync(queue, "1", "A");
        var dead = Assert.Single(await TakeDeadAsync(queue, 1));
        Volatile.Write(ref broken, false);

        // As the shovel of the management UI does it: to the queue through the default exchange, with the message as it is.
        await using (var channel = await rabbit.Connection.CreateChannelAsync(cancellationToken: Ct))
            await channel.BasicPublishAsync(string.Empty, queue, mandatory: true, new BasicProperties(dead.BasicProperties), dead.Body, Ct);

        await UntilAsync(() => consumer.Handled.Count == 4);
        await consumer.StopAsync(Ct);

        var last = consumer.Handled.Last().Message;
        Assert.Equal(("a.key", "A", Guid.Parse(dead.BasicProperties.MessageId!)), (last.RoutingKey, last.TenantId, last.MessageId));
    }

    [Fact(DisplayName = "A message in work when the consumer stops stays in the queue")]
    public async Task Stop_keeps_the_message()
    {
        const string queue = "stop";
        using var consumer = new Consumer(rabbit.Connection, queue, _ => throw new TimeoutException(),
            new RabbitMqConsumerOptions { RetryDelays = [TimeSpan.FromMinutes(5)] });
        await consumer.StartedAsync();
        await SendAsync(queue, "1", "A");
        await UntilAsync(() => consumer.Handled.Count == 1);
        await consumer.StopAsync(Ct);

        for (var i = 0; i < 100 && await CountAsync(queue) == 0; i++)
            await Task.Delay(50, Ct);
        Assert.Equal(1u, await CountAsync(queue));
    }
}
