using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public static class TenantSettingExtensions
{
    public static string? GetSettingValue(this TenantInfo? tenant, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (tenant?.TenantInterfaces is not { } interfaces)
            return null;

        return interfaces
            .Where(i => i?.Settings is not null)
            .SelectMany(i => i.Settings)
            .FirstOrDefault(s => s is not null && string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
            ?.Value;
    }

    // For singletons that serve many tenants and are handed a tenant id instead of a scoped ITenantContext.
    public static async Task<string> GetRequiredSettingValueAsync(
        this ITenantStore tenantStore, string tenantId, string key, CancellationToken ct = default)
    {
        var tenant = await tenantStore.FindAsync(tenantId, ct);
        if (tenant is null || !tenant.IsActive)
            throw new InvalidOperationException($"Tenant '{tenantId}' not found or inactive.");
        return tenant.GetSettingValue(key)
            ?? throw new InvalidOperationException($"Tenant '{tenantId}' has no '{key}' setting.");
    }
}
