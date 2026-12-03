namespace Aero.Shared.Application.Tenancy;

public static class TenantContextExtensions
{
    public static string GetRequiredSettingValue(this ITenantContext tenantContext, string key)
    {
        if (!tenantContext.IsResolved)
            throw new InvalidOperationException($"No tenant is set, so setting '{key}' cannot be read.");
        return tenantContext.GetSettingValue(key)
            ?? throw new InvalidOperationException($"Tenant '{tenantContext.TenantId}' has no '{key}' setting.");
    }
}
