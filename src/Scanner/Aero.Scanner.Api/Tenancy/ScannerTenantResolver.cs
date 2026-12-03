using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Scanner.Api.Tenancy;

// Sets the scope's tenant and reads its Scanner connection string from the tenant's settings,
// so the AeroScanDataContext registration never has to block on it.
public sealed class ScannerTenantResolver(ITenantContext tenantContext)
{
    public string? ScannerConnectionString { get; private set; }

    public void Resolve(TenantInfo tenant)
    {
        tenantContext.Set(tenant);
        ScannerConnectionString = tenantContext.FindSetting(TenantInterfaceSettingConst.ScannerConnectionStringKey)
            ?? throw new InvalidOperationException($"Tenant '{tenant.Id}' has no '{TenantInterfaceSettingConst.ScannerConnectionStringKey}' setting.");
    }
}
