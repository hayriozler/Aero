using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public interface ITenantProvisioner
{
    Task UpsertTenantAsync(string id, string name, IReadOnlyList<TenantInterfaceInfo> tenantInterfaces, bool isActive = true, CancellationToken ct = default);
}
