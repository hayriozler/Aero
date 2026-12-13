using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Publishing;
using Aero.TextMessageParser.Infrastructure;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace Aero.TextMessageParser.Api.Tests.Publishing;

/// <summary>One throw-away RabbitMQ container. Tests skip themselves without Docker.</summary>
public sealed class BrokerFixture : IAsyncLifetime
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

/// <summary>The publisher against a real RabbitMQ.</summary>
[Trait("Kind", "RabbitMq")]
public class RabbitMqPublisherTests(BrokerFixture broker) : IClassFixture<BrokerFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ServiceProvider Services()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton(broker.Connection);
        services.AddTextMessageParserPublishing();
        return services.BuildServiceProvider();
    }

    private static MessageEnvelope Message(string tenantId) => new(Guid.NewGuid(), MessageTypes.DepartureBaggage,
        BaggageTopology.Version, tenantId, DateTimeOffset.UtcNow, "LH400:12NOV", null, null, false, JsonSerializer.SerializeToElement(new { id = 1 }));

    [Fact(DisplayName = "Publisher: without the Scanner's queue the publish fails; with it the message arrives persistent, with its id and tenant")]
    public async Task Publish_needs_a_queue()
    {
        await using var provider = Services();
        var publisher = provider.GetRequiredService<IParsedEventPublisher>();
        var message = Message("alpha");

        await Assert.ThrowsAnyAsync<Exception>(() => publisher.PublishAsync(message, Ct));

        await using var channel = await broker.Connection.CreateChannelAsync(cancellationToken: Ct);
        var queue = BaggageTopology.Queue("alpha");
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Ct);
        await channel.QueueBindAsync(queue, BaggageTopology.Exchange, BaggageTopology.BindingKey("alpha"), cancellationToken: Ct);

        await publisher.PublishAsync(message, Ct);
        // Another tenant has no queue of its own and does not reach this one.
        await Assert.ThrowsAnyAsync<Exception>(() => publisher.PublishAsync(Message("beta"), Ct));

        var received = await channel.BasicGetAsync(queue, autoAck: true, Ct);
        Assert.NotNull(received);
        Check.Equal(message.MessageId.ToString(), received.BasicProperties.MessageId, "Stable message id.");
        Check.True(received.BasicProperties.Persistent, "Survives a broker restart.");
        Check.Equal("alpha", System.Text.Encoding.UTF8.GetString((byte[])received.BasicProperties.Headers![BaggageTopology.TenantHeader]!), "Tenant header.");
        Check.Equal(message.MessageId, JsonSerializer.Deserialize<MessageEnvelope>(received.Body.Span, JsonSerializerOptions.Web)!.MessageId, "Envelope.");
        Check.True(await channel.BasicGetAsync(queue, autoAck: true, Ct) is null, "One message.");
    }
}
