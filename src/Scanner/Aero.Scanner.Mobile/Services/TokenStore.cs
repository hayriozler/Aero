namespace Aero.Scanner.Mobile.Services;

/// <summary>Keeps the session tokens in the platform keystore (Android Keystore through SecureStorage).</summary>
public interface ITokenStore
{
    Task<StoredSession?> GetAsync();
    Task SaveAsync(StoredSession session);
    Task ClearAsync();
}

public sealed record StoredSession(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, string Username, string? RealName);

public sealed class SecureTokenStore : ITokenStore
{
    private const string _accesskey = "auth.access";
    private const string _refreshkey = "auth.refresh";
    private const string _expireskey = "auth.expires";
    private const string _userkey = "auth.user";
    private const string _realnamekey = "auth.realname";

    public async Task<StoredSession?> GetAsync()
    {
        try
        {
            var access = await SecureStorage.Default.GetAsync(_accesskey);
            var refresh = await SecureStorage.Default.GetAsync(_refreshkey);
            var user = await SecureStorage.Default.GetAsync(_userkey);
            if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh) || string.IsNullOrEmpty(user))
                return null;

            var expires = DateTimeOffset.TryParse(await SecureStorage.Default.GetAsync(_expireskey), out var e) ? e : DateTimeOffset.MinValue;
            return new StoredSession(access, refresh, expires, user, await SecureStorage.Default.GetAsync(_realnamekey));
        }
        catch (Exception)
        {
            // The keystore can be unreadable after a restore or a lock-screen change; treat it as signed out.
            SecureStorage.Default.RemoveAll();
            return null;
        }
    }

    public async Task SaveAsync(StoredSession s)
    {
        await SecureStorage.Default.SetAsync(_accesskey, s.AccessToken);
        await SecureStorage.Default.SetAsync(_refreshkey, s.RefreshToken);
        await SecureStorage.Default.SetAsync(_expireskey, s.ExpiresAt.ToString("O"));
        await SecureStorage.Default.SetAsync(_userkey, s.Username);
        await SecureStorage.Default.SetAsync(_realnamekey, s.RealName ?? string.Empty);
    }

    public Task ClearAsync()
    {
        SecureStorage.Default.RemoveAll();
        return Task.CompletedTask;
    }
}
