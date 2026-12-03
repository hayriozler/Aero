using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain.Tenancy;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Tenancy;

public sealed class TenantProvisioner(
    IDbContextFactory<TenantDbContext> contextFactory,
    IStringProtector protector,
    ITenantStore store,
    TimeProvider clock) : ITenantProvisioner
{
    // Callers pass plain values; the ones flagged IsEncrypted are encrypted here before they are stored.
    public async Task UpsertTenantAsync(string id, string name,
        IReadOnlyList<TenantInterfaceInfo> tenantInterfaces, bool isActive = true, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();

        var tenant = await db.TenantSet.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tenant is null)
        {
            tenant = Tenant.Create(id, name, now);
            db.TenantSet.Add(tenant);
        }
        tenant.Update(isActive, now);

        var existingInterfaces = await db.TenantInterfaceSet.Where(i => i.TenantId == id).ToListAsync(ct);
        var existingSettings = await db.TenantInterfaceSettingSet.Where(s => s.TenantId == id).ToListAsync(ct);

        foreach (var tenantInterface in tenantInterfaces)
        {
            var existingInterface = existingInterfaces.FirstOrDefault(i => string.Equals(i.InterfaceCode, tenantInterface.InterfaceCode, StringComparison.OrdinalIgnoreCase));
            if (existingInterface is null)
                db.TenantInterfaceSet.Add(TenantInterface.Create(id, tenantInterface.InterfaceCode, true, now));

            foreach (var setting in tenantInterface.Settings)
            {
                var stored = setting.IsEncrypted ? protector.Protect(setting.Value) : setting.Value;
                var existingSetting = existingSettings.FirstOrDefault(s => string.Equals(s.Key, setting.Key, StringComparison.OrdinalIgnoreCase));
                if (existingSetting is null)
                    db.TenantInterfaceSettingSet.Add(TenantInterfaceSetting.Create(id, setting.Key, stored, setting.IsEncrypted, now));
                else
                    existingSetting.Update(stored, setting.IsEncrypted, now);
            }
        }

        await db.SaveChangesAsync(ct);
        store.Invalidate();
    }
}
