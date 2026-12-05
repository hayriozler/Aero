using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Settings;

public sealed class SettingsService(IFidsDbContext db, ITenantTimeZones timeZones, ITenantContext tenant) : ISettingsService
{
    public async Task<string> GetTimeZoneAsync(CancellationToken ct) =>
        await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.TimeZone)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct) ?? timeZones.Get(tenant.TenantId);

    public async Task SetTimeZoneAsync(string timeZoneId, CancellationToken ct)
    {
        timeZoneId = timeZoneId?.Trim() ?? "";
        if (timeZoneId.Length == 0)
            throw new FidsValidationException("Time zone is required.");

        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new FidsValidationException($"'{timeZoneId}' is not a known time zone. Use a name such as Europe/Istanbul.");
        }

        var setting = await db.FidsSettingSet.FirstOrDefaultAsync(s => s.Key == FidsSettingKeys.TimeZone, ct);
        if (setting is null)
            db.FidsSettingSet.Add(FidsSetting.Create(FidsSettingKeys.TimeZone, timeZoneId));
        else
            setting.UpdateValue(timeZoneId);

        await db.SaveChangesAsync(ct);
        timeZones.Set(tenant.TenantId, timeZoneId);
    }
}
