using System.Text.Json;
using Aero.Shared.Contracts.Responses;
using Aero.Scanner.Mobile.Localization;

namespace Aero.Scanner.Mobile.Services;

public sealed record ApiResult<T>(bool Success, T? Data, string? Error, int StatusCode = 0)
{
    public static ApiResult<T> Ok(T? data, int status = 200) => new(true, data, null, status);
    public static ApiResult<T> Fail(string error, int status = 0) => new(false, default, error, status);
}

internal static class ApiResponseReader
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Reads the <c>ApiResponse&lt;T&gt;</c> envelope every Aero API wraps its payload in.</summary>
    public static async Task<ApiResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        if (response.IsSuccessStatusCode)
        {
            if (status == 204) return ApiResult<T>.Ok(default, status);
            try
            {
                var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(Json, ct);
                return ApiResult<T>.Ok(envelope is null ? default : envelope.Data, status);
            }
            catch (JsonException)
            {
                return ApiResult<T>.Fail(Strings.ErrorUnexpectedResponse, status);
            }
        }
        return ApiResult<T>.Fail(await ReadErrorAsync(response, ct), status);
    }

    /// <summary>User-facing message for a failed call; 5xx never exposes server details.</summary>
    public static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        if (status >= 500) return Strings.ErrorServer;
        if (status == 401) return Strings.ErrorUnauthorized;
        if (status == 403) return Strings.ErrorForbidden;

        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                var messages = errors.EnumerateArray()
                    .Select(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var m) ? m.GetString() : null)
                    .Where(m => !string.IsNullOrWhiteSpace(m));
                var joined = string.Join(" ", messages);
                if (joined.Length > 0) return joined;
            }
        }
        catch (JsonException) { }

        return Strings.ErrorRequestFailed;
    }
}
