using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;

namespace Aero.Scanner.Api.Tenancy;

public sealed class ScannerTenantResolver(ITenantContext tenantContext)
{
    public string? ScannerConnectionString { get; private set; }

    public async Task ResolveAsync(TenantInfo tenant)
    {
        tenantContext.Set(tenant);
        ScannerConnectionString = await tenantContext.GetSettingValueAsync(TenantInterfaceSettingConst.ScannerConnectionStringKey)
            ?? throw new InvalidOperationException($"Tenant '{tenant.Id}' has no '{TenantInterfaceSettingConst.ScannerConnectionStringKey}' setting.");
    }
}
