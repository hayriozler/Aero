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

    public async Task<IReadOnlyDictionary<string, string>> GetRemarkColorsAsync(CancellationToken ct) =>
        RemarkStyleReader.Merge(await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.RemarkColors)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct));

    public async Task SetRemarkColorsAsync(IReadOnlyDictionary<string, string> colors, CancellationToken ct)
    {
        var changed = new Dictionary<string, string>();
        foreach (var (tone, color) in colors)
        {
            if (!RemarkColors.Defaults.TryGetValue(tone, out var fallback))
                throw new FidsValidationException($"'{tone}' is not a remark tone.");
            var trimmed = color?.Trim() ?? "";
            if (!RemarkColors.IsValid(trimmed))
                throw new FidsValidationException($"'{color}' is not a colour for '{tone}'. Use a value such as #0f7a3d.");
            if (!string.Equals(trimmed, fallback, StringComparison.OrdinalIgnoreCase))
                changed[tone] = trimmed.ToLowerInvariant();
        }

        var setting = await db.FidsSettingSet.FirstOrDefaultAsync(s => s.Key == FidsSettingKeys.RemarkColors, ct);
        if (changed.Count == 0)
        {
            if (setting is not null)
                db.FidsSettingSet.Remove(setting);
        }
        else
        {
            var json = System.Text.Json.JsonSerializer.Serialize(changed);
            if (setting is null)
                db.FidsSettingSet.Add(FidsSetting.Create(FidsSettingKeys.RemarkColors, json));
            else
                setting.UpdateValue(json);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<string> GetDefaultLanguageAsync(CancellationToken ct) =>
        ScreenTexts.NormalizeLanguage(await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.DefaultLanguage)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct)) ?? ScreenTexts.DefaultLanguage;

    public async Task SetDefaultLanguageAsync(string language, CancellationToken ct)
    {
        var code = ScreenTexts.NormalizeLanguage(language)
            ?? throw new FidsValidationException($"'{language}' is not a language of the screens. Use one of: {string.Join(", ", ScreenTexts.Languages.Select(l => l.Code))}.");

        var setting = await db.FidsSettingSet.FirstOrDefaultAsync(s => s.Key == FidsSettingKeys.DefaultLanguage, ct);
        if (setting is null)
            db.FidsSettingSet.Add(FidsSetting.Create(FidsSettingKeys.DefaultLanguage, code));
        else
            setting.UpdateValue(code);

        await db.SaveChangesAsync(ct);
    }
}
