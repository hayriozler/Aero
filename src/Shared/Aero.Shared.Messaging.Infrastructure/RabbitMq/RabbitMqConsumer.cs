using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aero.Shared.Application.Tenancy;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Aero.Shared.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// Consumes one durable queue of a topic exchange. The messages of a tenant are handled one at a time, in order; tenants do not
/// wait for each other. A message that fails is tried again after each delay of <see cref="RabbitMqConsumerOptions.RetryDelays"/>,
/// and then goes to the queue "{queue}.dead", as does one with no tenant. A consumer can instead keep a message whose failure is
/// not its own fault (<see cref="KeepTrying"/>): it goes back to the queue and is tried until it works.
/// <para>
/// The queue itself is declared durable, with the arguments of its binding only, so that a broker that already has a queue
/// without arguments does not have to be changed: the consumer publishes to the dead-letter queue itself. A message moved from there back to its queue keeps its routing key and id.
/// </para>
/// </summary>
public abstract class RabbitMqConsumer(QueueBinding binding, ILogger logger, RabbitMqConsumerOptions? options = null) : BackgroundService
{
    public const string TenantHeader = "tenant";
    public const string OriginalRoutingKeyHeader = "x-original-routing-key";
    public const string ErrorHeader = "x-error";
    public const string AttemptsHeader = "x-attempts";

    private readonly RabbitMqConsumerOptions _options = options ?? new();
    private readonly Dictionary<string, Lane> _lanes = [];
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private CancellationTokenSource? _stop;
    private IChannel? _channel;

    public static string DeadLetterQueueOf(string queue) => queue + ".dead";

    /// <summary>The broker connection, when the consumer should start; null when it has nothing to consume from.</summary>
    protected abstract Task<IConnection?> ConnectAsync(CancellationToken ct);

    /// <summary>Handles one message of a tenant. False refuses it: it is dead-lettered without another attempt.</summary>
    protected abstract Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct);

    /// <summary>
    /// True for a failure that says nothing about the message, such as a database that is down: after the retries the message
    /// is not dead-lettered but put back in its queue. It keeps its place there only with a prefetch of 1.
    /// </summary>
    protected virtual bool KeepTrying(Exception failure) => false;

    // A broker that cannot be reached must not stop the host: every failure is logged and tried again later.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stop = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (await ConnectAsync(stoppingToken) is { } connection)
                        await SubscribeAsync(connection, _stop.Token);
                    return;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Could not start consuming {Queue}; trying again in {Seconds} seconds.", binding.Queue, _options.ConnectRetry.TotalSeconds);
                }

                await Task.Delay(_options.ConnectRetry, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    // What is not acknowledged when the channel closes goes back to the queue.
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_stop is not null)
            await _stop.CancelAsync();
        await base.StopAsync(cancellationToken);
        Task[] running;
        lock (_lanes)
            running = [.. _lanes.Values.Select(l => l.Tail)];
        await Task.WhenAll(running).WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_channel is not null)
            await _channel.DisposeAsync();
        _channel = null;
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        _stop?.Dispose();
        _channelLock.Dispose();
        base.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task SubscribeAsync(IConnection connection, CancellationToken ct)
    {
        if (_channel is not null)
            await _channel.DisposeAsync();

        // Confirms, so that a message is acknowledged only once the broker has its dead-letter copy.
        var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        _channel = channel;
        await channel.ExchangeDeclareAsync(binding.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync(binding.Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: binding.Arguments is null ? null : new Dictionary<string, object?>(binding.Arguments), cancellationToken: ct);
        await channel.QueueDeclareAsync(DeadLetterQueueOf(binding.Queue), durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        foreach (var routingKey in binding.RoutingKeys)
            await channel.QueueBindAsync(binding.Queue, binding.Exchange, routingKey, cancellationToken: ct);

        // More than one, so that the messages of one tenant do not sit in front of those of the others.
        await channel.BasicQosAsync(prefetchSize: 0, _options.Prefetch, global: false, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, ea) =>
        {
            BusTraffic.Received(logger, ea.Exchange, ea.RoutingKey, ea.BasicProperties.Type, ea.BasicProperties.MessageId,
                ea.BasicProperties.ContentEncoding, ea.Body, ea.BasicProperties.Headers);

            // The body is only valid until this returns.
            var delivery = Delivery.Of(ea);
            lock (_lanes)
            {
                if (!_lanes.TryGetValue(delivery.TenantId, out var lane))
                    _lanes[delivery.TenantId] = lane = new Lane();
                lane.Tail = RunAfterAsync(lane.Tail, lane, channel, delivery, ct);
            }

            return Task.CompletedTask;
        };

        await channel.BasicConsumeAsync(binding.Queue, autoAck: false, consumer, cancellationToken: ct);
    }

    private async Task RunAfterAsync(Task previous, Lane lane, IChannel channel, Delivery delivery, CancellationToken ct)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);
        if (ct.IsCancellationRequested)
            return;

        try
        {
            await ProcessAsync(lane, channel, delivery, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // Neither acknowledged nor dead-lettered: the broker did not take it. It goes back to the queue.
            logger.LogError("Could not settle a message of {Queue} with routing key {RoutingKey}: {Error}. {Stack}",
                binding.Queue, delivery.RoutingKey, InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
            await ReturnToQueueAsync(channel, delivery, ct);
        }
    }

    private async Task ProcessAsync(Lane lane, IChannel channel, Delivery delivery, CancellationToken ct)
    {
        if (delivery.TenantId.Length == 0)
        {
            logger.LogWarning("Dead-lettering a message of {Queue} with no '{Header}' header; routing key {RoutingKey}.",
                binding.Queue, TenantHeader, delivery.RoutingKey);
            await DeadLetterAsync(channel, delivery, "NoTenant", attempts: 0, ct);
            return;
        }

        using var tenantScope = logger.BeginTenantScope(delivery.TenantId);

        // A tenant whose messages keep failing is given no retries, and after several in a row only a trial now and then:
        // its messages must not pile up unacknowledged until the others get none.
        if (lane.GivenUp >= _options.GivenUpBeforeDown && Environment.TickCount64 < lane.TrialAt)
        {
            await DeadLetterAsync(channel, delivery, "TenantFailing", attempts: 0, ct);
            return;
        }

        var retries = lane.GivenUp == 0 ? _options.RetryDelays.Count : 0;
        for (var attempt = 1; ; attempt++)
        {
            string error;
            var keep = false;
            try
            {
                var message = new ConsumedMessage(delivery.TenantId, delivery.RoutingKey, delivery.Body, delivery.MessageId, delivery.Headers);
                var accepted = await HandleAsync(message, ct);
                lane.GivenUp = 0;
                if (accepted)
                    await AcknowledgeAsync(channel, delivery, ct);
                else
                    await DeadLetterAsync(channel, delivery, "Refused", attempt, ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                error = InboxErrors.Describe(ex);
                keep = KeepTrying(ex);
                // Without the exception message, which can carry parts of the payload.
                logger.LogError("Handling a message of {Queue} with routing key {RoutingKey} failed, attempt {Attempt} of {Attempts}: {Error}. {Stack}",
                    binding.Queue, delivery.RoutingKey, attempt, (keep ? _options.RetryDelays.Count : retries) + 1, error, InboxErrors.StackOf(ex));
            }

            if (keep)
            {
                // Back to the queue after the retries, so that no message stays unacknowledged for long (the broker closes
                // the channel of a consumer that holds one too long).
                if (attempt > _options.RetryDelays.Count)
                {
                    await RequeueAsync(channel, delivery, ct);
                    return;
                }
            }
            else if (attempt > retries)
            {
                lane.GivenUp++;
                lane.TrialAt = Environment.TickCount64 + (long)_options.TrialEvery.TotalMilliseconds;
                await DeadLetterAsync(channel, delivery, error, attempt, ct);
                return;
            }

            await Task.Delay(_options.RetryDelays[attempt - 1], ct);
        }
    }

    private async Task RequeueAsync(IChannel channel, Delivery delivery, CancellationToken ct)
    {
        await _channelLock.WaitAsync(ct);
        try
        {
            await channel.BasicNackAsync(delivery.Tag, multiple: false, requeue: true, ct);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    private async Task DeadLetterAsync(IChannel channel, Delivery delivery, string error, int attempts, CancellationToken ct)
    {
        var headers = new Dictionary<string, object?>
        {
            [OriginalRoutingKeyHeader] = delivery.RoutingKey,
            [ErrorHeader] = error,
            [AttemptsHeader] = attempts,
        };
        if (delivery.TenantId.Length > 0)
            headers[TenantHeader] = delivery.TenantId;
        var properties = new BasicProperties
        {
            ContentType = delivery.ContentType,
            MessageId = delivery.MessageId.ToString(),
            Persistent = true,
            Headers = headers,
        };

        await _channelLock.WaitAsync(ct);
        try
        {
            // Mandatory: it throws when there is no such queue, and the message is then not acknowledged.
            await channel.BasicPublishAsync(string.Empty, DeadLetterQueueOf(binding.Queue), mandatory: true, properties, delivery.Body, ct);
            await channel.BasicAckAsync(delivery.Tag, multiple: false, ct);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    private async Task AcknowledgeAsync(IChannel channel, Delivery delivery, CancellationToken ct)
    {
        await _channelLock.WaitAsync(ct);
        try
        {
            await channel.BasicAckAsync(delivery.Tag, multiple: false, ct);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    private async Task ReturnToQueueAsync(IChannel channel, Delivery delivery, CancellationToken ct)
    {
        try
        {
            await Task.Delay(_options.ConnectRetry, ct);
            await _channelLock.WaitAsync(ct);
            try
            {
                await channel.BasicNackAsync(delivery.Tag, multiple: false, requeue: true, ct);
            }
            finally
            {
                _channelLock.Release();
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The channel is gone, so the broker has the message again already.
            logger.LogWarning("Could not return a message to {Queue}: {Error}.", binding.Queue, InboxErrors.Describe(ex));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private sealed class Lane
    {
        public Task Tail = Task.CompletedTask;
        public int GivenUp;
        public long TrialAt;
    }

    private sealed record Delivery(ulong Tag, string TenantId, string RoutingKey, byte[] Body, Guid MessageId, string? ContentType,
        IReadOnlyDictionary<string, string> Headers)
    {
        public static Delivery Of(BasicDeliverEventArgs ea)
        {
            var tenantId = Header(ea.BasicProperties, TenantHeader)?.Trim() ?? string.Empty;
            return new Delivery(ea.DeliveryTag, tenantId,
                Header(ea.BasicProperties, OriginalRoutingKeyHeader) ?? ea.RoutingKey,
                ea.Body.ToArray(), IdOf(ea.BasicProperties.MessageId, tenantId), ea.BasicProperties.ContentType,
                HeadersOf(ea.BasicProperties));
        }

        // The id the publisher gave. A publisher that gives none gets one per delivery, kept for the retries and the
        // dead-letter copy: an id made of the content would take a flight returning to an earlier state for a repeat.
        private static Guid IdOf(string? messageId, string tenantId)
        {
            if (string.IsNullOrEmpty(messageId))
                return Guid.NewGuid();
            if (Guid.TryParse(messageId, out var id))
                return id;
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{tenantId}|{messageId}")));
            return new Guid(hash.AsSpan(0, 16));
        }

        private static string? Header(IReadOnlyBasicProperties properties, string name) =>
            properties.Headers is { } headers && headers.TryGetValue(name, out var raw) ? Text(raw) : null;

        private static Dictionary<string, string> HeadersOf(IReadOnlyBasicProperties properties)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, raw) in properties.Headers ?? new Dictionary<string, object?>())
                if (Text(raw) is { } text)
                    result[key] = text;
            return result;
        }

        private static string? Text(object? raw) =>
            raw switch { byte[] bytes => Encoding.UTF8.GetString(bytes), string text => text, _ => raw?.ToString() };
    }
}
