namespace Aero.Shared.Domain.Tenancy;

public sealed class TenantInterfaceSetting
{
    public string TenantId { get; private set; } = string.Empty;
    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public bool IsEncrypted { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    private TenantInterfaceSetting() { }

    public static TenantInterfaceSetting Create(string tenantId, string key, string value, bool isEncrypted, DateTimeOffset now) => new()
    {
        TenantId = tenantId,
        Key = key,
        Value = value,
        IsEncrypted = isEncrypted,
        CreatedAt = now,
        UpdatedAt = now
    };

    public void Update(string value, bool isEncrypted, DateTimeOffset now)
    {
        Value = value;
        IsEncrypted = isEncrypted;
        UpdatedAt = now;
    }
}
