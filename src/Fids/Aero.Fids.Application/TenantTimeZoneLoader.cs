using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application;

public interface ITenantTimeZoneLoader
{
    // Reads the tenant's time zone from FIDS's own settings into ITenantTimeZones. False when the setting is not there.
    Task<bool> LoadAsync(string tenantId, CancellationToken ct);
}

public sealed class TenantTimeZoneLoader(
    IFidsDbContextFactory dbFactory, ITenantStore tenantStore, ITenantTimeZones timeZones) : ITenantTimeZoneLoader
{
    public async Task<bool> LoadAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        await using var db = dbFactory.Create(connectionString);
        var timeZone = await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.TimeZone)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(timeZone))
            return false;

        timeZones.Set(tenantId, timeZone);
        return true;
    }
}
