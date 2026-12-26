using Aero.Flight.Contracts.Datasets;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Aero.Fids.Application.Datasets;

/// <summary>Why a dataset request did not give data: an error reply of Flight, or a local failure (see <see cref="DatasetFailureCodes"/>).</summary>
public sealed record DatasetFailure(string Code, string Message, bool Retryable, IReadOnlyList<string> Reasons);

// Codes of failures that have no reply of Flight behind them.
public static class DatasetFailureCodes
{
    public const string Timeout = "timeout";
    public const string SendFailed = "send_failed";
    public const string InvalidReply = "invalid_reply";
}

public sealed record DatasetResult<T>(T? Data, string? TenantTimeZone, int Count, DatasetFailure? Failure)
{
    public bool Succeeded => Failure is null;
}

/// <summary>Asks Aero Flight for a dataset over RabbitMQ and waits for the one reply that carries the request's id.</summary>
public interface IDatasetClient
{
    Task<DatasetResult<T>> RequestAsync<T>(string tenantId, string dataset, DatasetFilters filters, CancellationToken ct);
}

/// <summary>Puts a request on the wire. The implementation declares the reply queue before it publishes.</summary>
public interface IDatasetTransport
{
    Task SendAsync(string tenantId, Guid requestId, ReadOnlyMemory<byte> body, CancellationToken ct);
}

/// <summary>The reply consumer hands every reply it reads to this.</summary>
public interface IDatasetReplySink
{
    /// <summary>Completes the request the reply belongs to. A late reply, one for another tenant or one nobody waits for is ignored; false then.</summary>
    bool Complete(string tenantId, string requestId, ReadOnlyMemory<byte> body);
}

/// <summary>
/// Registers a request before it is published, so that a fast reply is not lost, and waits for it (30 seconds by default).
/// A reply never makes the caller throw: the outcome says what went wrong.
/// </summary>
public sealed class DatasetClient(IDatasetTransport transport, TimeProvider clock, ILogger<DatasetClient> logger, TimeSpan? timeout = null)
    : IDatasetClient, IDatasetReplySink
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;
    private readonly ConcurrentDictionary<Guid, Pending> _pending = new();

    public int PendingCount => _pending.Count;

    public async Task<DatasetResult<T>> RequestAsync<T>(string tenantId, string dataset, DatasetFilters filters, CancellationToken ct)
    {
        var requestId = Guid.NewGuid();
        var request = new DatasetRequest(
            DatasetLimits.SchemaVersion, requestId.ToString(), tenantId, dataset, new DatasetReplyTo(DatasetServices.Fids), clock.GetUtcNow(), filters);
        var pending = new Pending(tenantId);
        _pending[requestId] = pending;
        try
        {
            try
            {
                await transport.SendAsync(tenantId, requestId, JsonSerializer.SerializeToUtf8Bytes(request, DatasetJson.Options), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not send the {Dataset} request {RequestId} of tenant {TenantId}.", dataset, requestId, tenantId);
                return Failed<T>(DatasetFailureCodes.SendFailed, "The request could not be sent to RabbitMQ.", retryable: true);
            }

            byte[] body;
            try
            {
                body = await pending.Reply.Task.WaitAsync(_timeout, ct);
            }
            catch (TimeoutException)
            {
                logger.LogWarning("No reply to the {Dataset} request {RequestId} of tenant {TenantId} within {Seconds} seconds.",
                    dataset, requestId, tenantId, _timeout.TotalSeconds);
                return Failed<T>(DatasetFailureCodes.Timeout,
                    $"No answer from Flight within {_timeout.TotalSeconds:0} seconds.", retryable: true);
            }

            return DatasetReplyReader.Read<T>(body, requestId.ToString(), tenantId, dataset, logger);
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
        }
    }

    public bool Complete(string tenantId, string requestId, ReadOnlyMemory<byte> body)
    {
        if (!Guid.TryParse(requestId, out var id) || !_pending.TryGetValue(id, out var pending))
            return false;
        if (!string.Equals(pending.TenantId, tenantId, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Ignored a dataset reply {RequestId} whose tenant {TenantId} is not the one that asked.", requestId, tenantId);
            return false;
        }

        return pending.Reply.TrySetResult(body.ToArray());
    }

    private static DatasetResult<T> Failed<T>(string code, string message, bool retryable) =>
        new(default, null, 0, new DatasetFailure(code, message, retryable, []));

    private sealed class Pending(string tenantId)
    {
        public string TenantId { get; } = tenantId;
        public TaskCompletionSource<byte[]> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

/// <summary>Reads a reply message: a gzip success, or the plain JSON of an error.</summary>
public static class DatasetReplyReader
{
    public static DatasetResult<T> Read<T>(byte[] body, string requestId, string tenantId, string dataset, ILogger logger)
    {
        try
        {
            var json = IsGzip(body) ? DatasetGzip.Decompress(body) : body;
            var reply = JsonSerializer.Deserialize<DatasetReply<T>>(json, DatasetJson.Options);
            if (reply is null || !string.Equals(reply.RequestId, requestId, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(reply.Tenant, tenantId, StringComparison.OrdinalIgnoreCase))
                return Invalid<T>("The reply does not belong to the request.");

            if (reply.Status == DatasetStatuses.Error)
            {
                var error = reply.Error;
                return new(default, null, 0, error is null
                    ? new DatasetFailure(DatasetErrorCodes.InternalError, "Flight answered with an error and no description.", true, [])
                    : new DatasetFailure(error.Code, error.Message, error.Retryable,
                        [.. (error.Details ?? []).Select(d => string.IsNullOrEmpty(d.Field) ? d.Message : $"{d.Field}: {d.Message}")]));
            }

            if (reply.Status != DatasetStatuses.Completed || reply.Data is null)
                return Invalid<T>($"The reply has status '{reply.Status}' and {(reply.Data is null ? "no data" : "data")}.");
            if (!string.Equals(reply.Dataset, dataset, StringComparison.OrdinalIgnoreCase))
                return Invalid<T>($"The reply is for the dataset '{reply.Dataset}', not '{dataset}'.");

            return new(reply.Data, reply.TenantTimeZone, reply.Count ?? 0, null);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException)
        {
            // Without the exception message, which can carry parts of the payload.
            logger.LogError("The reply to dataset request {RequestId} of tenant {TenantId} could not be read: {Error}.", requestId, tenantId, ex.GetType().Name);
            return Invalid<T>("The reply could not be read.");
        }
    }

    private static DatasetResult<T> Invalid<T>(string message) =>
        new(default, null, 0, new DatasetFailure(DatasetFailureCodes.InvalidReply, message, true, []));

    private static bool IsGzip(byte[] body) => body.Length >= 2 && body[0] == 0x1f && body[1] == 0x8b;
}
