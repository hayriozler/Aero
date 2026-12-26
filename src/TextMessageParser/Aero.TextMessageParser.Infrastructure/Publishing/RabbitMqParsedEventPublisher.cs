using System.Collections.Concurrent;
using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.TextMessageParser.Application.Publishing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Aero.TextMessageParser.Infrastructure.Publishing;

/// <summary>
/// Publishes with publisher confirms and as mandatory, so a publish returns only when a queue has the message: without the
/// queue of the Scanner it fails and the event stays. One channel per tenant, replaced after a failure.
/// </summary>
internal sealed class RabbitMqParsedEventPublisher(IServiceProvider services, IServiceProviderIsService registered)
    : IParsedEventPublisher, IAsyncDisposable
{
    private static readonly TimeSpan _publishTimeout = TimeSpan.FromSeconds(30);

    // The dispatcher publishes for a tenant from one run at a time, so a channel is never used concurrently.
    private readonly ConcurrentDictionary<string, IChannel> _channels = new(StringComparer.OrdinalIgnoreCase);

    public bool IsConfigured => registered.IsService(typeof(IConnection));

    public async Task PublishAsync(MessageEnvelope message, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_publishTimeout);
        try
        {
            var channel = await ChannelAsync(message.TenantId, timeout.Token);
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                Persistent = true,
                MessageId = message.MessageId.ToString(),
                Headers = new Dictionary<string, object?> { [BaggageTopology.TenantHeader] = message.TenantId },
            };
            var routingKey = BaggageTopology.RoutingKey(message.TenantId, message.Type);
            var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
            await channel.BasicPublishAsync(BaggageTopology.Exchange, routingKey, mandatory: true, properties, body, timeout.Token);
            if (services.GetService<ILogger<RabbitMqParsedEventPublisher>>() is { } logger)
                BusTraffic.Sent(logger, BaggageTopology.Exchange, routingKey, properties.Type, properties.MessageId, properties.ContentEncoding, body, properties.Headers);
        }
        catch
        {
            await DropAsync(message.TenantId);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var tenantId in _channels.Keys)
            await DropAsync(tenantId);
    }

    private async Task<IChannel> ChannelAsync(string tenantId, CancellationToken ct)
    {
        if (_channels.TryGetValue(tenantId, out var open) && open.IsOpen)
            return open;
        await DropAsync(tenantId);

        var channel = await services.GetRequiredService<IConnection>().CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        _channels[tenantId] = channel;
        // Publishing to an exchange that does not exist closes the channel.
        await channel.ExchangeDeclareAsync(BaggageTopology.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        return channel;
    }

    private async Task DropAsync(string tenantId)
    {
        if (!_channels.TryRemove(tenantId, out var channel))
            return;
        try
        {
            await channel.DisposeAsync();
        }
        catch (Exception)
        {
            // The connection is gone, and the channel with it.
        }
    }
}
