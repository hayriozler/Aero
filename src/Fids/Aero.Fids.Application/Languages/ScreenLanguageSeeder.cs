using System.Text.Json;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Languages;

/// <summary>
/// Puts the built-in languages and their wording in a tenant's database. It runs on every migration run, and remembers what
/// it has added (<see cref="FidsSettingKeys.SeededTexts"/>): a language or text an admin removed or changed stays that way,
/// and a text that is new in the catalog still arrives.
/// </summary>
public static class ScreenLanguageSeeder
{
    /// <summary>How many languages and texts were added.</summary>
    public static async Task<int> SeedAsync(IFidsDbContext db, CancellationToken ct)
    {
        var marker = await db.FidsSettingSet.FirstOrDefaultAsync(s => s.Key == FidsSettingKeys.SeededTexts, ct);
        var seeded = marker is null ? [] : JsonSerializer.Deserialize<HashSet<string>>(marker.Value) ?? [];
        var languages = (await db.ScreenLanguageSet.Select(l => l.Code).ToListAsync(ct)).ToHashSet();
        var translated = (await db.ScreenTranslationSet.Select(t => new { t.LanguageCode, t.Key }).ToListAsync(ct))
            .Select(t => $"{t.LanguageCode}/{t.Key}")
            .ToHashSet();

        var added = 0;
        var marked = false;
        foreach (var language in BuiltInLanguages.All)
        {
            var isNew = seeded.Add(language.Code);
            marked |= isNew;
            if (!languages.Contains(language.Code))
            {
                // Removed by an admin after it was seeded. English is the one language that always comes back.
                if (!isNew && language.Code != ScreenTexts.DefaultLanguage)
                    continue;
                db.ScreenLanguageSet.Add(ScreenLanguage.Create(language.Code, language.Name, language.IsRightToLeft));
                added++;
            }

            foreach (var (key, text) in language.Texts)
            {
                var id = $"{language.Code}/{key}";
                if (!seeded.Add(id))
                    continue;
                marked = true;
                if (translated.Contains(id))
                    continue;
                db.ScreenTranslationSet.Add(ScreenTranslation.Create(language.Code, key, text));
                added++;
            }
        }

        if (!marked && added == 0)
            return 0;

        var json = JsonSerializer.Serialize(seeded);
        if (marker is null)
            db.FidsSettingSet.Add(FidsSetting.Create(FidsSettingKeys.SeededTexts, json));
        else
            marker.UpdateValue(json);

        await db.SaveChangesAsync(ct);
        return added;
    }
}
