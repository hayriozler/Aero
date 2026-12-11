using Aero.Scanner.Mobile.Localization;

namespace Aero.Scanner.Mobile.Services;

/// <summary>
/// Typed access to the gateway. Every call returns an <see cref="ApiResult{T}"/>: failures carry a message fit for the
/// operator and are never thrown or swallowed.
/// </summary>
public sealed class ApiClient(HttpClient http)
{
    public Task<ApiResult<T>> GetAsync<T>(string path, CancellationToken ct = default) =>
        SendAsync<T>(() => http.GetAsync(path, ct), ct);

    /// <summary>
    /// GET for the Scanner endpoints that return plain JSON (flights, bags, containers, terminals, ...) instead of the
    /// <c>ApiResponse</c> envelope; see docs/review/scanner-contract.md.
    /// </summary>
    public Task<ApiResult<T>> GetPlainAsync<T>(string path, CancellationToken ct = default) =>
        SendAsync<T>(() => http.GetAsync(path, ct), ct, plain: true);

    /// <summary>POST for the plain-JSON Scanner endpoints (see <see cref="GetPlainAsync{T}"/>).</summary>
    public Task<ApiResult<T>> PostPlainAsync<T>(string path, object? body, CancellationToken ct = default) =>
        SendAsync<T>(() => http.PostAsJsonAsync(path, body, ApiResponseReader.Json, ct), ct, plain: true);

    /// <summary>PUT for the plain-JSON Scanner endpoints (see <see cref="GetPlainAsync{T}"/>).</summary>
    public Task<ApiResult<T>> PutPlainAsync<T>(string path, object? body, CancellationToken ct = default) =>
        SendAsync<T>(() => http.PutAsJsonAsync(path, body, ApiResponseReader.Json, ct), ct, plain: true);

    /// <summary>Asks the server whether <paramref name="password"/> is the exit password (the ExitPassword setting). True when it is.</summary>
    public async Task<ApiResult<bool>> CheckExitPasswordAsync(string password, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/hht/exit-check", new Aero.Scanner.Contracts.Requests.ExitCheckRequest(password), ApiResponseReader.Json, ct);
            if (response.IsSuccessStatusCode) return ApiResult<bool>.Ok(true, (int)response.StatusCode);
            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden) return ApiResult<bool>.Ok(false, 403);
            return ApiResult<bool>.Fail(response.StatusCode == System.Net.HttpStatusCode.Unauthorized ? Strings.ErrorUnauthorized : Strings.ErrorRequestFailed, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return ApiResult<bool>.Fail(Strings.ErrorNetwork);
        }
    }

    public Task<ApiResult<T>> PostAsync<T>(string path, object? body, CancellationToken ct = default) =>
        SendAsync<T>(() => http.PostAsJsonAsync(path, body, ApiResponseReader.Json, ct), ct);

    public Task<ApiResult<T>> PutAsync<T>(string path, object? body, CancellationToken ct = default) =>
        SendAsync<T>(() => http.PutAsJsonAsync(path, body, ApiResponseReader.Json, ct), ct);

    public Task<ApiResult<bool>> DeleteAsync(string path, CancellationToken ct = default) =>
        SendAsync<bool>(() => http.DeleteAsync(path, ct), ct);

    private static async Task<ApiResult<T>> SendAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken ct, bool plain = false)
    {
        try
        {
            using var response = await send();
            return plain
                ? await ApiResponseReader.ReadPlainAsync<T>(response, ct)
                : await ApiResponseReader.ReadAsync<T>(response, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            // No route to the gateway, DNS failure, TLS failure or the 30 s timeout.
            return ApiResult<T>.Fail(Strings.ErrorNetwork);
        }
    }
}
