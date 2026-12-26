using System.Collections.Concurrent;
using System.Text.Json;
using Aero.Shared.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

/// <summary>The answer to a flights request: the rows, or the reason there are none.</summary>
internal sealed record FlightDatasetResult(IReadOnlyList<FlightDatasetRow>? Rows, string? TimeZone, string? ErrorCode, string? ErrorMessage, bool Retryable)
{
    public bool IsCompleted => Rows is not null;

    public static FlightDatasetResult Completed(IReadOnlyList<FlightDatasetRow> rows, string? timeZone) => new(rows, timeZone, null, null, false);

    public static FlightDatasetResult Failed(string code, string? message, bool retryable) => new(null, null, code, message, retryable);
}

internal sealed record ReplyMessage(string? Type, string? ContentEncoding, byte[] Body);

internal interface IFlightDatasetClient
{
    /// <summary>Asks Flight for the flights of one direction (A or D) between two dates. Never throws except when cancelled.</summary>
    Task<FlightDatasetResult> RequestFlightsAsync(string tenantId, string direction, DateOnly start, DateOnly end, CancellationToken ct);
}

// Sends the dataset request over RabbitMQ and waits for the reply with the id of the request on the Scanner reply queue.
internal sealed class FlightDatasetClient(IServiceProvider services, TimeProvider clock, ILogger<FlightDatasetClient> logger)
    : IFlightDatasetClient, IAsyncDisposable
{
    internal const string NoBroker = "no_broker";
    internal const string NoReply = "no_reply";
    internal const string BadReply = "bad_reply";

    private readonly ConcurrentDictionary<string, TaskCompletionSource<ReplyMessage>> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private IChannel? _channel;

    // Ready after the consumer runs: the reply queue is declared and bound before the first request goes out.
    private async Task<IChannel?> ChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true } open)
            return open;

        await _startLock.WaitAsync(ct);
        try
        {
            if (_channel is { IsOpen: true } again)
                return again;
            if (services.GetService<IConnection>() is not { } connection)
                return null;

            if (_channel is not null)
                await _channel.DisposeAsync();
            var channel = await connection.CreateChannelAsync(cancellationToken: ct);
            await channel.ExchangeDeclareAsync(FlightDataset.RequestExchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
            await channel.ExchangeDeclareAsync(FlightDataset.ReplyExchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
            await channel.QueueDeclareAsync(FlightDataset.ReplyQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await channel.QueueDeclareAsync(FlightDataset.ReplyDeadQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await channel.QueueBindAsync(FlightDataset.ReplyQueue, FlightDataset.ReplyExchange, FlightDataset.ReplyBinding, cancellationToken: ct);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, ea) =>
            {
                Receive(ea.RoutingKey, ea.BasicProperties, ea.Body.ToArray());
                return Task.CompletedTask;
            };
            // A reply nobody waits for any more is not worth keeping, so no acknowledgements.
            await channel.BasicConsumeAsync(FlightDataset.ReplyQueue, autoAck: true, consumer, cancellationToken: ct);
            _channel = channel;
            return channel;
        }
        finally
        {
            _startLock.Release();
        }
    }

    public async Task<FlightDatasetResult> RequestFlightsAsync(string tenantId, string direction, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var requestId = Guid.NewGuid().ToString();
        var waiting = new TaskCompletionSource<ReplyMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var channel = await ChannelAsync(ct);
            if (channel is null)
                return FlightDatasetResult.Failed(NoBroker, "No 'rabbitmq' connection is configured.", retryable: true);

            // Registered before publishing, so that a fast reply is not missed.
            _pending[requestId] = waiting;
            var request = new DatasetRequest(FlightDataset.SchemaVersion, requestId, tenantId, FlightDataset.Flights,
                new DatasetReplyTo(FlightDataset.Service), clock.GetUtcNow(),
                new DatasetFilters(start, end, direction, [FlightDataset.DefaultFlightTypeCode], [], []));
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                MessageId = requestId,
                Persistent = true,
                Expiration = ((int)FlightDataset.RequestTtl.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Headers = new Dictionary<string, object?>
                {
                    [FlightDataset.TenantHeader] = tenantId,
                    [FlightDataset.RequestIdHeader] = requestId,
                    [FlightDataset.ReplyServiceHeader] = FlightDataset.Service,
                },
            };
            var bodyBytes = JsonSerializer.SerializeToUtf8Bytes(request, FlightDataset.Json);
            await channel.BasicPublishAsync(FlightDataset.RequestExchange, FlightDataset.RequestRoutingKey, mandatory: false, properties,
                bodyBytes, ct);
            logger.LogDebug("{EventName}: sent {Direction} flights request for tenant {Tenant}, {Start} to {End}, request {RequestId}",
                "RBMQ-Flight-Dataset", direction, tenantId, start, end, requestId);
            BusTraffic.Sent(logger, FlightDataset.RequestExchange, FlightDataset.RequestRoutingKey,
                properties.ContentType, properties.MessageId, properties.ContentEncoding,
                bodyBytes, properties.Headers);

            ReplyMessage reply;
            try
            {
                reply = await waiting.Task.WaitAsync(FlightDataset.ReplyTimeout, clock, ct);
            }
            catch (TimeoutException)
            {
                logger.LogWarning("No answer from Flight to request {RequestId} for tenant {TenantId} within {Seconds} seconds.",
                    requestId, tenantId, FlightDataset.ReplyTimeout.TotalSeconds);
                return FlightDatasetResult.Failed(NoReply, "No answer from Flight.", retryable: true);
            }

            return Read(reply, requestId, tenantId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Sending the flights request {RequestId} for tenant {TenantId} failed.", requestId, tenantId);
            return FlightDatasetResult.Failed(NoBroker, "The request could not be sent.", retryable: true);
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
        }
    }

    // The reply is matched by the request id, which is also the correlation id and the end of the routing key.
    private void Receive(string routingKey, IReadOnlyBasicProperties properties, byte[] body)
    {
        logger.LogDebug("{EventName}: received reply, routingKey {RoutingKey}, type {Type}, {Bytes} bytes",
            "RBMQ-Flight-Dataset", routingKey, properties.Type, body.Length);
        BusTraffic.Received(logger, FlightDataset.ReplyExchange, routingKey,
            properties.Type, properties.MessageId, properties.ContentEncoding,
            body, properties.Headers);

        var requestId = properties.CorrelationId;
        if (string.IsNullOrEmpty(requestId) && routingKey.StartsWith(FlightDataset.Service + ".", StringComparison.Ordinal))
            requestId = routingKey[(FlightDataset.Service.Length + 1)..];

        if (string.IsNullOrEmpty(requestId) || !_pending.TryGetValue(requestId, out var waiting))
        {
            // Late or for nobody: ignored.
            logger.LogDebug("Ignoring a dataset reply with routing key {RoutingKey}: nothing waits for it.", routingKey);
            return;
        }

        waiting.TrySetResult(new ReplyMessage(properties.Type, properties.ContentEncoding, body));
    }

    internal FlightDatasetResult Read(ReplyMessage reply, string requestId, string tenantId)
    {
        try
        {
            var gzip = string.Equals(reply.ContentEncoding, FlightDataset.GzipEncoding, StringComparison.OrdinalIgnoreCase);
            var json = gzip ? FlightDataset.Decompress(reply.Body) : reply.Body;

            if (reply.Type == FlightDataset.ErrorType)
            {
                var error = JsonSerializer.Deserialize<DatasetReply<JsonElement?>>(json, FlightDataset.Json)?.Error;
                if (error is null)
                    return FlightDatasetResult.Failed(BadReply, "The error reply has no error.", retryable: true);

                logger.LogWarning("Flight refused request {RequestId} for tenant {TenantId}: {Code} {Message} {Details}",
                    requestId, tenantId, error.Code, error.Message,
                    string.Join("; ", (error.Details ?? []).Select(d => $"{d.Field} {d.Code}")));
                return FlightDatasetResult.Failed(error.Code, error.Message, error.Retryable);
            }

            var completed = JsonSerializer.Deserialize<DatasetReply<List<FlightDatasetRow>>>(json, FlightDataset.Json);
            if (completed is null || completed.Status != FlightDataset.Completed || completed.Data is null)
                return FlightDatasetResult.Failed(BadReply, "The reply is not a completed flights reply.", retryable: true);
            // Never trust the tenant of a message: the reply must be for the tenant that asked.
            if (!string.Equals(completed.Tenant, tenantId, StringComparison.OrdinalIgnoreCase))
                return FlightDatasetResult.Failed(BadReply, "The reply is for another tenant.", retryable: false);

            return FlightDatasetResult.Completed(completed.Data, completed.TenantTimeZone);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            logger.LogError("The reply to request {RequestId} could not be read: {Error}", requestId, ex.GetType().Name);
            return FlightDatasetResult.Failed(BadReply, "The reply could not be read.", retryable: true);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
            await _channel.DisposeAsync();
        _startLock.Dispose();
    }
}
