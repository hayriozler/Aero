namespace Aero.Shared.Contracts.Tenancy;

public sealed record TenantInfo(string Id, string Name, string HomeAirport, bool IsActive, IReadOnlyList<TenantInterfaceInfo> TenantInterfaces)
{
    // Settings are plain text here (encrypted ones are decrypted by the tenant store).
    public string? FindSetting(string key)
        => TenantInterfaces.Select(i => i.Find(key)).FirstOrDefault(v => v is not null);

    public string GetSetting(string key)
        => FindSetting(key) ?? throw new InvalidOperationException($"Tenant '{Id}' has no setting '{key}'.");
}
