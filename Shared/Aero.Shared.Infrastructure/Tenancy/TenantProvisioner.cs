using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Tenancy;

public sealed class TenantProvisioner(
    IDbContextFactory<TenantDbContext> contextFactory,
    IStringProtector protector,
    ITenantStore store,
    TimeProvider clock) : ITenantProvisioner
{
    public async Task UpsertAsync(string id, string name, string connectionString, string homeAirportCode,
        bool isActive = true, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);

        var protectedConnectionString = protector.Protect(connectionString);
        var existing = await db.TenantSet.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (existing is null)
            db.TenantSet.Add(Tenant.Create(id, name, protectedConnectionString, homeAirportCode, isActive, clock.GetUtcNow()));
        else
            existing.Update(name, protectedConnectionString, homeAirportCode, isActive, clock.GetUtcNow());

        await db.SaveChangesAsync(ct);
        store.Invalidate();
    }
}
