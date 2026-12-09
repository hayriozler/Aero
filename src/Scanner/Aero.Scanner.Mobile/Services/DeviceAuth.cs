using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Mobile.Config;

namespace Aero.Scanner.Mobile.Services;

/// <summary>
/// The handheld authenticates as a device, never as a user: it sends its name (HhtName) and the installation key
/// to the API and gets a short-lived token for the company the device is assigned to. The token lives in memory only;
/// a new one is requested when it is missing, about to expire or rejected. Uses its own HTTP client so it never goes
/// through <see cref="AuthHandler"/>.
/// </summary>
public sealed class DeviceAuth(IHttpClientFactory httpFactory, AppConfig config)
{
    public const string HttpClientName = "auth";

    private static readonly TimeSpan _expirySkew = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    /// <summary>Why the last token request failed (null when it worked); shown instead of a bare "unauthorized".</summary>
    public string? LastError { get; private set; }

    public async Task<string?> GetAccessTokenAsync(CancellationToken ct)
    {
        if (_token is not null && _expiresAt - _expirySkew > DateTimeOffset.UtcNow) return _token;
        return await RequestAsync(staleToken: _token, ct);
    }

    /// <summary>The API rejected <paramref name="staleToken"/>: get a new one (unless another call already did).</summary>
    public Task<string?> RefreshAsync(string staleToken, CancellationToken ct) => RequestAsync(staleToken, ct);

    private async Task<string?> RequestAsync(string? staleToken, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            // Another caller got a fresh token while this one waited.
            if (_token is not null && _token != staleToken && _expiresAt - _expirySkew > DateTimeOffset.UtcNow) return _token;

            try
            {
                var client = httpFactory.CreateClient(HttpClientName);
                using var response = await client.PostAsJsonAsync(
                    "/api/auth/device-token",
                    new DeviceTokenRequest(config.HhtName.Trim(), config.DeviceKey ?? string.Empty),
                    ApiResponseReader.Json, ct);

                if (!response.IsSuccessStatusCode)
                {
                    _token = null;
                    LastError = response.StatusCode switch
                    {
                        System.Net.HttpStatusCode.Unauthorized => Localization.Strings.DeviceNotAllowed,
                        System.Net.HttpStatusCode.NotFound => Localization.Strings.DeviceTenantNotFound,
                        _ => Localization.Strings.ErrorRequestFailed
                    };
                    return null;
                }

                var body = await response.Content.ReadFromJsonAsync<DeviceTokenResponse>(ApiResponseReader.Json, ct);
                if (body is null) return null;

                _token = body.Token;
                _expiresAt = new DateTimeOffset(DateTime.SpecifyKind(body.ExpiresAt, DateTimeKind.Utc));
                LastError = null;
                return _token;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                LastError = Localization.Strings.ErrorNetwork;
                return null;
            }
        }
        finally
        {
            _lock.Release();
        }
    }
}
