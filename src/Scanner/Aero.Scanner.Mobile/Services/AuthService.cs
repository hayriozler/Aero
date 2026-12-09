using Aero.Scanner.Mobile.Localization;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;

namespace Aero.Scanner.Mobile.Services;

/// <summary>Sign-in, silent refresh and sign-out. Uses its own HTTP client so it never goes through <see cref="AuthHandler"/>.</summary>
public sealed class AuthService(IHttpClientFactory httpFactory, ITokenStore store)
{
    public const string HttpClientName = "auth";

    private static readonly TimeSpan _expirySkew = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private StoredSession? _session;
    private bool _loaded;

    /// <summary>Raised when the refresh token is rejected or the user signs out; the UI goes back to the login page.</summary>
    public event Action? SessionEnded;

    public string? Username => _session?.Username;
    public string? RealName => _session?.RealName;
    public bool IsSignedIn => _session is not null;

    /// <summary>Loads the stored session. Signed out when nothing is stored or the server rejects the refresh token.</summary>
    public async Task<bool> RestoreAsync(CancellationToken ct = default)
    {
        await EnsureLoadedAsync();
        if (_session is null) return false;
        if (_session.ExpiresAt - _expirySkew > DateTimeOffset.UtcNow) return true;

        // Expired: refresh now. A network failure keeps the session so an offline HHT can still open.
        var outcome = await RefreshAsync(_session.AccessToken, ct);
        return outcome != RefreshOutcome.Rejected;
    }

    public async Task<ApiResult<LoginResponse>> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        try
        {
            var client = httpFactory.CreateClient(HttpClientName);
            using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(username.Trim(), password), ApiResponseReader.Json, ct);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return ApiResult<LoginResponse>.Fail(Strings.LoginTenantNotFound, 404);

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                return ApiResult<LoginResponse>.Fail(Strings.LoginInvalidCredentials, 401);

            var result = await ApiResponseReader.ReadAsync<LoginResponse>(response, ct);
            if (!result.Success || result.Data is null)
                return result.Success ? ApiResult<LoginResponse>.Fail(Strings.ErrorUnexpectedResponse) : result;

            await SetSessionAsync(result.Data);
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return ApiResult<LoginResponse>.Fail(Strings.ErrorNetwork);
        }
    }

    public async Task LogoutAsync()
    {
        var refresh = _session?.RefreshToken;
        if (!string.IsNullOrEmpty(refresh))
        {
            try
            {
                // Best effort: revoke server side, but never block signing out on the network.
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var _ = await httpFactory.CreateClient(HttpClientName)
                    .PostAsJsonAsync("/api/auth/logout", new LogoutRequest(refresh), ApiResponseReader.Json, cts.Token);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException) { }
        }
        await EndSessionAsync();
    }

    /// <summary>Access token for the next request, refreshed first when it is about to expire.</summary>
    public async Task<string?> GetAccessTokenAsync(CancellationToken ct)
    {
        await EnsureLoadedAsync();
        if (_session is null) return null;
        if (_session.ExpiresAt - _expirySkew <= DateTimeOffset.UtcNow)
            await RefreshAsync(_session.AccessToken, ct);
        return _session?.AccessToken;
    }

    public enum RefreshOutcome { Refreshed, Rejected, Unavailable }

    /// <summary>
    /// Exchanges the refresh token. <paramref name="staleAccessToken"/> is the token the caller just used: when another
    /// call already replaced it, nothing is sent (the refresh token is single use).
    /// </summary>
    public async Task<RefreshOutcome> RefreshAsync(string staleAccessToken, CancellationToken ct = default)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync();
            if (_session is null) return RefreshOutcome.Rejected;
            if (_session.AccessToken != staleAccessToken) return RefreshOutcome.Refreshed;

            try
            {
                var client = httpFactory.CreateClient(HttpClientName);
                using var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(_session.RefreshToken), ApiResponseReader.Json, ct);

                if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.BadRequest)
                {
                    await EndSessionAsync();
                    return RefreshOutcome.Rejected;
                }

                var result = await ApiResponseReader.ReadAsync<LoginResponse>(response, ct);
                if (!result.Success || result.Data is null) return RefreshOutcome.Unavailable;

                await SetSessionAsync(result.Data);
                return RefreshOutcome.Refreshed;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                return RefreshOutcome.Unavailable;
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public Task EndSessionAsync()
    {
        var wasSignedIn = _session is not null;
        _session = null;
        _loaded = true;
        var clear = store.ClearAsync();
        if (wasSignedIn) MainThread.BeginInvokeOnMainThread(() => SessionEnded?.Invoke());
        return clear;
    }

    private async Task SetSessionAsync(LoginResponse r)
    {
        _session = new StoredSession(r.Token, r.RefreshToken, r.ExpiresAt, r.Username, r.RealName);
        _loaded = true;
        await store.SaveAsync(_session);
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        _session = await store.GetAsync();
        _loaded = true;
    }
}
