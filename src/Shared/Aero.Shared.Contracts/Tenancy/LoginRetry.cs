namespace Aero.Shared.Contracts.Tenancy;

public static class LoginRetry
{
    public const int MaxLength = 64;

    // Only the username and tenant travel back to the login page. The password is never part of the URL.
    public static string Url(string error, string? tenant, string? username, string? returnQuery = null)
    {
        var url = "/login?error=" + Uri.EscapeDataString(error);
        if (Clean(tenant) is { Length: > 0 } t)
            url += "&tenant=" + Uri.EscapeDataString(t);
        if (Clean(username) is { Length: > 0 } u)
            url += "&username=" + Uri.EscapeDataString(u);
        return url + returnQuery;
    }

    public static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        if (trimmed.Length <= MaxLength)
            return trimmed;
        var cut = char.IsHighSurrogate(trimmed[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return trimmed[..cut];
    }
}
