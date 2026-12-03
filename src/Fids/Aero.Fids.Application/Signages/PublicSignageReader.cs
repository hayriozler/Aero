using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Signages;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Signages;

public sealed class PublicSignageReader(
    IFidsDbContextFactory dbFactory, ITenantStore tenantStore, ITenantTimeZones timeZones, TimeProvider clock) : IPublicSignageReader
{
    public async Task<IReadOnlyList<ActiveSignageItem>> GetActiveAsync(string tenantId, CancellationToken ct)
    {
        await using var db = await CreateDbAsync(tenantId, ct);
        // The signage start and end dates are calendar dates at the tenant, not UTC dates.
        var today = TenantLocalTime.DateOf(clock.GetUtcNow(), timeZones.Get(tenantId));
        return await db.SignageImageSet.AsNoTracking()
            .Where(s => s.IsActive && (s.StartDate == null || s.StartDate <= today) && (s.EndDate == null || s.EndDate >= today))
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new ActiveSignageItem(s.Id, s.Name, s.DisplayOrder))
            .ToListAsync(ct);
    }

    public async Task<(byte[] Data, string ContentType)?> GetImageAsync(string tenantId, long id, CancellationToken ct)
    {
        await using var db = await CreateDbAsync(tenantId, ct);
        var image = await db.SignageImageSet.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        return image is null ? null : (image.ImageData, image.ContentType);
    }

    private async Task<IFidsDbContext> CreateDbAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        return dbFactory.Create(connectionString);
    }
}
