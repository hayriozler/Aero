using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aero.Flight.Contracts.Datasets;

public sealed record DatasetRequest(
    int SchemaVersion,
    string? RequestId,
    string? Tenant,
    string? Dataset,
    DatasetReplyTo? Reply,
    DateTimeOffset? RequestedAt,
    DatasetFilters? Filters);

public sealed record DatasetReplyTo(string? Service);

// One filter record for every dataset: flights uses the first six, metadata the last two.
public sealed record DatasetFilters(
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    string? Direction = null,
    IReadOnlyList<string>? FlightTypeCodes = null,
    IReadOnlyList<string>? Statuses = null,
    IReadOnlyList<string>? Resources = null,
    IReadOnlyList<string>? Names = null,
    DateTimeOffset? Since = null);

public sealed record DatasetReply<TData>(
    int SchemaVersion,
    string RequestId,
    string Tenant,
    string Dataset,
    string Status,
    DateTimeOffset GeneratedAt,
    string? TenantTimeZone = null,
    int? Count = null,
    IReadOnlyDictionary<string, int>? Counts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TData? Data = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DatasetError? Error = null);

public sealed record DatasetError(
    string Code,
    string Message,
    bool Retryable,
    int? RetryAfterSeconds = null,
    IReadOnlyList<DatasetErrorDetail>? Details = null);

public sealed record DatasetErrorDetail(string Field, string Code, string Message);

public static class DatasetJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
