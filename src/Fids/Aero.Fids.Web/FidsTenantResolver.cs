using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Fids.Web;

// Sets the scope's tenant and loads its FIDS connection string up front, so the FidsDbContext registration never has to block on it.
public sealed class FidsTenantResolver(ITenantContext tenantContext, IInterfaceSettingsManager interfaceSettings)
{
    public string? FidsConnectionString { get; private set; }

    public async Task ResolveAsync(TenantInfo tenant, CancellationToken ct)
    {
        tenantContext.Set(tenant);
        FidsConnectionString = await interfaceSettings.FindAsync(tenant.Id, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
    }
}
