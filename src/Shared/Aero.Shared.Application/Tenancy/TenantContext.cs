using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public sealed class TenantContext(ITenantStore tenantStore) : ITenantContext
{
    private TenantInfo? _tenant;

    public string TenantId => _tenant?.Id ?? string.Empty;

    public bool IsResolved => _tenant is not null;

    public async Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default)
    {
        var tenantId = _tenant?.Id;
        if (tenantId is null)
            return null;

        _tenant = await tenantStore.FindAsync(tenantId, cancellationToken);
        return GetSettingValue(key);
    }

    public string? GetSettingValue(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (_tenant?.TenantInterfaces is not { } interfaces)
            return null;

        return interfaces
            .Where(i => i?.Settings is not null)
            .SelectMany(i => i.Settings)
            .FirstOrDefault(s => s is not null && string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
            ?.Value;
    }

    public void Set(TenantInfo tenant) => _tenant = tenant;
}
