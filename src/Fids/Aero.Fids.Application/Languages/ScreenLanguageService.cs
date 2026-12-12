using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Languages;

public sealed class ScreenLanguageService(IFidsDbContext db, ITenantContext tenant, IScreenLanguageRegistry registry) : IScreenLanguageService
{
    public async Task<IReadOnlyList<ScreenLanguageSummary>> ListAsync(CancellationToken ct)
    {
        var languages = await db.ScreenLanguageSet.AsNoTracking().ToListAsync(ct);
        var translations = (await db.ScreenTranslationSet.AsNoTracking().ToListAsync(ct)).ToLookup(t => t.LanguageCode);
        return [.. languages
            .OrderBy(l => l.Code != ScreenTexts.DefaultLanguage)
            .ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .Select(l => new ScreenLanguageSummary(l.Code, l.Name, l.IsRightToLeft, Untranslated(l.Code, translations[l.Code])))];
    }

    private static int Untranslated(string code, IEnumerable<ScreenTranslation> translations)
    {
        // English is never untranslated: the catalog is written in it.
        if (code == ScreenTexts.DefaultLanguage)
            return 0;
        var done = translations.Where(t => t.IsHidden || !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Key).ToHashSet();
        return ScreenTexts.All.Count(t => !done.Contains(t.Key));
    }

    public async Task<string> CreateAsync(string code, string name, bool isRightToLeft, CancellationToken ct)
    {
        var normalized = ScreenLanguage.NormalizeCode(code)
            ?? throw new FidsValidationException($"'{code}' is not a language code. Use a code such as de, fr or pt-br.");
        name = ValidName(name);
        if (await db.ScreenLanguageSet.AnyAsync(l => l.Code == normalized, ct))
            throw new FidsValidationException($"There already is a language with the code '{normalized}'.");

        db.ScreenLanguageSet.Add(ScreenLanguage.Create(normalized, name, isRightToLeft));
        await SaveAsync(ct);
        return normalized;
    }

    public async Task UpdateAsync(string code, string name, bool isRightToLeft, CancellationToken ct)
    {
        var language = await FindAsync(code, ct);
        language.Update(ValidName(name), isRightToLeft);
        await SaveAsync(ct);
    }

    public async Task DeleteAsync(string code, CancellationToken ct)
    {
        var language = await FindAsync(code, ct);
        if (language.Code == ScreenTexts.DefaultLanguage)
            throw new FidsValidationException("English cannot be removed: other languages fall back to it.");

        var isDefault = await db.FidsSettingSet.AnyAsync(s => s.Key == FidsSettingKeys.DefaultLanguage && s.Value == language.Code, ct);
        if (isDefault)
            throw new FidsValidationException($"'{language.Name}' is the default language. Choose another one in Settings first.");

        var clients = await db.DisplayClientSet.Where(d => d.Language == language.Code).Select(d => d.Name).ToListAsync(ct);
        if (clients.Count > 0)
            throw new FidsValidationException($"'{language.Name}' is the language of display client(s) {string.Join(", ", clients)}. Change them first.");

        db.ScreenTranslationSet.RemoveRange(await db.ScreenTranslationSet.Where(t => t.LanguageCode == language.Code).ToListAsync(ct));
        db.ScreenLanguageSet.Remove(language);
        await SaveAsync(ct);
    }

    public async Task<IReadOnlyList<TranslationRow>> GetTranslationsAsync(string code, CancellationToken ct)
    {
        var language = await FindAsync(code, ct);
        var rows = await db.ScreenTranslationSet.AsNoTracking()
            .Where(t => t.LanguageCode == language.Code || t.LanguageCode == ScreenTexts.DefaultLanguage)
            .ToListAsync(ct);
        var own = rows.Where(t => t.LanguageCode == language.Code).ToDictionary(t => t.Key);
        var english = language.Code == ScreenTexts.DefaultLanguage
            ? ScreenTexts.Defaults
            : new TenantScreenLanguages([], rows, null, LanguageRotation.Off).TextsFor(ScreenTexts.DefaultLanguage);

        return [.. ScreenTexts.All.Select(entry =>
        {
            var translation = own.GetValueOrDefault(entry.Key);
            return new TranslationRow(entry.Group, entry.Key, english[entry.Key], entry.Optional,
                translation?.Text ?? "", entry.Optional && translation is { IsHidden: true });
        })];
    }

    public async Task SaveTranslationsAsync(string code, IReadOnlyCollection<TranslationEdit> edits, CancellationToken ct)
    {
        var language = await FindAsync(code, ct);
        var existing = await db.ScreenTranslationSet.Where(t => t.LanguageCode == language.Code).ToDictionaryAsync(t => t.Key, ct);

        // Everything is checked before anything changes: this context lives as long as the admin's page, and a half-made
        // change would be saved by the next one.
        var checkedEdits = edits.Select(edit =>
        {
            var entry = ScreenTexts.Find(edit.Key) ?? throw new FidsValidationException($"'{edit.Key}' is not a screen text.");
            var text = edit.Text?.Trim() ?? "";
            Validate(entry, text);
            return (Entry: entry, Text: text, Hidden: edit.IsHidden && entry.Optional);
        }).ToList();

        foreach (var (entry, text, hidden) in checkedEdits)
        {

            var current = existing.GetValueOrDefault(entry.Key);
            if (text.Length == 0 && !hidden)
            {
                if (current is not null)
                    db.ScreenTranslationSet.Remove(current);
            }
            else if (current is null)
            {
                db.ScreenTranslationSet.Add(ScreenTranslation.Create(language.Code, entry.Key, text, hidden));
            }
            else
            {
                current.Update(text, hidden);
            }
        }

        await SaveAsync(ct);
    }

    private static void Validate(ScreenText entry, string text)
    {
        if (text.Length > ScreenTexts.MaxLength)
            throw new FidsValidationException($"{entry.Key}: a text can be at most {ScreenTexts.MaxLength} characters.");

        var allowed = ScreenTexts.PlaceholdersOf(entry.Default);
        var unknown = ScreenTexts.PlaceholdersOf(text).Except(allowed).ToList();
        if (unknown.Count > 0)
            throw new FidsValidationException($"{entry.Key}: {string.Join(", ", unknown)} is not filled in by the screen. " +
                (allowed.Count == 0 ? "This text has no placeholders." : $"Use {string.Join(", ", allowed)}."));
    }

    private static string ValidName(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length is 0 or > ScreenLanguage.MaxNameLength)
            throw new FidsValidationException($"Give the language its own name, at most {ScreenLanguage.MaxNameLength} characters.");
        return trimmed;
    }

    private async Task<ScreenLanguage> FindAsync(string code, CancellationToken ct)
    {
        var normalized = ScreenLanguage.NormalizeCode(code);
        return await db.ScreenLanguageSet.FirstOrDefaultAsync(l => l.Code == normalized, ct)
            ?? throw new FidsValidationException($"There is no language '{code}'.");
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        registry.Invalidate(tenant.TenantId);
    }
}
