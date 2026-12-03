using Aero.Fids.Domain.Signages;
using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Managers;
using Microsoft.EntityFrameworkCore;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Fids.Application.Signages;

public sealed class PublicSignageReader(
    IFidsDbContextFactory dbFactory, IInterfaceSettingsManager interfaceSettings, ITenantTimeZones timeZones, TimeProvider clock) : IPublicSignageReader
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
        var connectionString = await interfaceSettings.FindAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantId}'.");
        return dbFactory.Create(connectionString);
    }
}

