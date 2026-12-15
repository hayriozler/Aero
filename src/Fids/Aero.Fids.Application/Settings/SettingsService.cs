using Aero.Fids.Application.Languages;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Settings;

public sealed class SettingsService(
    IFidsDbContext db, ITenantTimeZones timeZones, ITenantContext tenant, IScreenLanguageRegistry languages) : ISettingsService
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

    public async Task<string> GetDefaultLanguageAsync(CancellationToken ct)
    {
        var saved = await ValueAsync(FidsSettingKeys.DefaultLanguage, ct);
        return saved is not null && await db.ScreenLanguageSet.AnyAsync(l => l.Code == saved, ct) ? saved : ScreenTexts.DefaultLanguage;
    }

    public async Task SetDefaultLanguageAsync(string language, CancellationToken ct)
    {
        var code = await RequireLanguageAsync(language, ct);
        await SaveValueAsync(FidsSettingKeys.DefaultLanguage, code, ct);
    }

    public async Task<int> GetRouteRotationSecondsAsync(CancellationToken ct) =>
        RouteRotation.Parse(await ValueAsync(FidsSettingKeys.RouteRotationSeconds, ct));

    public async Task SetRouteRotationSecondsAsync(int seconds, CancellationToken ct)
    {
        if (!RouteRotation.IsValid(seconds))
            throw new FidsValidationException(
                $"An airport stays between {RouteRotation.MinSeconds} and {RouteRotation.MaxSeconds} seconds.");

        await SaveValueAsync(FidsSettingKeys.RouteRotationSeconds, seconds.ToString(System.Globalization.CultureInfo.InvariantCulture), ct);
    }

    public async Task<LanguageRotation> GetLanguageRotationAsync(CancellationToken ct) =>
        LanguageRotationJson.Read(await ValueAsync(FidsSettingKeys.LanguageRotation, ct));

    public async Task SetLanguageRotationAsync(LanguageRotation rotation, CancellationToken ct)
    {
        if (rotation.Seconds is < LanguageRotation.MinSeconds or > LanguageRotation.MaxSeconds)
            throw new FidsValidationException(
                $"Each language stays between {LanguageRotation.MinSeconds} and {LanguageRotation.MaxSeconds} seconds.");

        var codes = new List<string>();
        foreach (var language in rotation.Languages)
            codes.Add(await RequireLanguageAsync(language, ct));
        codes = [.. codes.Distinct()];

        if (rotation.Enabled && codes.Count < 2)
            throw new FidsValidationException("Choose at least two languages to rotate through.");

        await SaveValueAsync(FidsSettingKeys.LanguageRotation, LanguageRotationJson.Write(rotation with { Languages = codes }), ct);
    }

    private async Task<string> RequireLanguageAsync(string? language, CancellationToken ct)
    {
        var code = ScreenLanguage.NormalizeCode(language);
        if (code is null || !await db.ScreenLanguageSet.AnyAsync(l => l.Code == code, ct))
            throw new FidsValidationException($"'{language}' is not a language of the screens. Add it under Languages first.");
        return code;
    }

    private Task<string?> ValueAsync(string key, CancellationToken ct) =>
        db.FidsSettingSet.AsNoTracking().Where(s => s.Key == key).Select(s => (string?)s.Value).FirstOrDefaultAsync(ct);

    // For the language settings: screens pick the change up at once.
    private async Task SaveValueAsync(string key, string value, CancellationToken ct)
    {
        var setting = await db.FidsSettingSet.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
            db.FidsSettingSet.Add(FidsSetting.Create(key, value));
        else
            setting.UpdateValue(value);

        await db.SaveChangesAsync(ct);
        languages.Invalidate(tenant.TenantId);
    }
}
