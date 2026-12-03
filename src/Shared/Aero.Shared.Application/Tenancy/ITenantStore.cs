using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public interface ITenantStore
{
    Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default);
    void Invalidate();
}
