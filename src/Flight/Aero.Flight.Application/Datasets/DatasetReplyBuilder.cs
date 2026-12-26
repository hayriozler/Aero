using System.Text.Json;
using Aero.Flight.Contracts.Datasets;

namespace Aero.Flight.Application.Datasets;

public sealed record DatasetReplyMessage(
    string RoutingKey, ReadOnlyMemory<byte> Body, string RequestId, string Type, string? ContentEncoding,
    string Tenant, string Dataset, int UncompressedBytes);

internal sealed class DatasetReplyBuilder(TimeProvider clock)
{
    public DatasetReplyMessage Success<TData>(
        string service, string requestId, string tenant, string dataset, string timeZone, int count,
        IReadOnlyDictionary<string, int>? counts, TData data)
    {
        var reply = new DatasetReply<TData>(DatasetLimits.SchemaVersion, requestId, tenant, dataset, DatasetStatuses.Completed,
            clock.GetUtcNow(), timeZone, count, counts, data);
        var json = JsonSerializer.SerializeToUtf8Bytes(reply, DatasetJson.Options);
        if (json.Length > DatasetLimits.MaxUncompressedBytes)
            return Failure(service, requestId, tenant, dataset, DatasetErrorCodes.ResultTooLarge,
                "The answer is too big. Narrow the window or the filters.");

        var gzip = DatasetGzip.Compress(json);
        if (gzip.Length > DatasetLimits.MaxCompressedBytes)
            return Failure(service, requestId, tenant, dataset, DatasetErrorCodes.ResultTooLarge,
                "The answer is too big. Narrow the window or the filters.");

        return new DatasetReplyMessage(RoutingKeys(service, requestId), gzip, requestId, DatasetMessageTypes.Reply,
            DatasetGzip.ContentEncoding, tenant, dataset, json.Length);
    }

    public DatasetReplyMessage Failure(
        string service, string requestId, string tenant, string dataset, string code, string message,
        IReadOnlyList<DatasetErrorDetail>? details = null)
    {
        var retryable = code is DatasetErrorCodes.Unavailable or DatasetErrorCodes.InternalError;
        var error = new DatasetError(code, message, retryable, code == DatasetErrorCodes.Unavailable ? 30 : null, details);
        var reply = new DatasetReply<object>(DatasetLimits.SchemaVersion, requestId, tenant, dataset, DatasetStatuses.Error,
            clock.GetUtcNow(), Error: error);
        var json = JsonSerializer.SerializeToUtf8Bytes(reply, DatasetJson.Options);
        return new DatasetReplyMessage(RoutingKeys(service, requestId), json, requestId, DatasetMessageTypes.Error, null,
            tenant, dataset, json.Length);
    }

    private static string RoutingKeys(string service, string requestId) =>
        Contracts.Topology.RoutingKeys.Datasets.ReplyKey(service, requestId);
}
