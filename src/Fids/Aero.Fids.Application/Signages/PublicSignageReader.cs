using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Signages;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Signages;

public sealed class PublicSignageReader(
    IFidsDbContextFactory dbFactory, ITenantContext tenantContext, ITenantTimeZones timeZones, TimeProvider clock) : IPublicSignageReader
{
    public async Task<IReadOnlyList<ActiveSignageItem>> GetActiveAsync(CancellationToken ct)
    {
        await using var db = await CreateDbAsync(ct);
        // The signage start and end dates are calendar dates at the tenant, not UTC dates.
        var today = TenantLocalTime.DateOf(clock.GetUtcNow(), timeZones.Get(tenantContext.TenantId));
        return await db.SignageImageSet.AsNoTracking()
            .Where(s => s.IsActive && (s.StartDate == null || s.StartDate <= today) && (s.EndDate == null || s.EndDate >= today))
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new ActiveSignageItem(s.Id, s.Name, s.DisplayOrder))
            .ToListAsync(ct);
    }

    public async Task<(byte[] Data, string ContentType)?> GetImageAsync(long id, CancellationToken ct)
    {
        await using var db = await CreateDbAsync(ct);
        var image = await db.SignageImageSet.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        return image is null ? null : (image.ImageData, image.ContentType);
    }

    private async Task<IFidsDbContext> CreateDbAsync(CancellationToken ct)
    {
        var connectionString = await tenantContext.GetSettingValueAsync(TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantContext.TenantId}'.");
        return dbFactory.Create(connectionString);
    }
}

