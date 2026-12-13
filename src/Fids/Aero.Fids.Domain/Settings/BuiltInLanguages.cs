namespace Aero.Fids.Domain.Settings;

/// <summary>A language every airport database starts with. <see cref="Texts"/> is empty for English, whose wording is the catalog itself.</summary>
public sealed record BuiltInLanguage(string Code, string Name, bool IsRightToLeft, IReadOnlyDictionary<string, string> Texts);

public static class BuiltInLanguages
{
    public static readonly IReadOnlyList<BuiltInLanguage> All =
    [
        new(ScreenTexts.DefaultLanguage, "English", false, new Dictionary<string, string>()),
        new("tr", "Türkçe", false, ScreenTextsTurkish.Texts),
        new("ar", "العربية", true, ScreenTextsArabic.Texts),
    ];
}
