using Aero.Fids.Domain.Settings;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Migrations.Seeders;

// Copies the tenant's settings from the tenant catalog into FIDS's own settings on every run, so a change made in the
// catalog reaches FIDS the next time the migrations run.
internal sealed partial class FidsSettingSeeder(FidsDbContext db, ITenantContext tenant, ILogger<FidsSettingSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct)
    {
        var timeZone = tenant.GetSettingValue(TenantInterfaceSettingConst.FidsTimeZoneKey);
        if (string.IsNullOrWhiteSpace(timeZone))
        {
            LogNoTimeZone(logger, tenant.TenantId, TenantInterfaceSettingConst.FidsTimeZoneKey);
            return;
        }

        var current = await db.FidsSettingSet.FirstOrDefaultAsync(s => s.Key == FidsSettingKeys.TimeZone, ct);
        if (current is null)
            db.FidsSettingSet.Add(FidsSetting.Create(FidsSettingKeys.TimeZone, timeZone));
        else if (current.Value != timeZone)
            current.UpdateValue(timeZone);
        else
            return;

        await db.SaveChangesAsync(ct);
        LogTimeZone(logger, timeZone);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "FIDS setting 'Display.TimeZone' set to the tenant's time zone {TimeZone}.")]
    private static partial void LogTimeZone(ILogger logger, string timeZone);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tenant {TenantId} has no {Key} setting; FIDS uses the time zone the Flight API reports.")]
    private static partial void LogNoTimeZone(ILogger logger, string tenantId, string key);
}
