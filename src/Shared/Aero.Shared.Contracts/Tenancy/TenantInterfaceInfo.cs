namespace Aero.Shared.Contracts.Tenancy;

// A setting as callers see it: Value is always plain text. IsEncrypted says whether it is stored encrypted in the tenant catalog.
public sealed record TenantInterfaceSettingInfo(string Key, string Value, bool IsEncrypted = false);

public sealed record TenantInterfaceInfo(string InterfaceCode, IReadOnlyList<TenantInterfaceSettingInfo> Settings)
{
    public string? Find(string key)
        => Settings.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;
}
