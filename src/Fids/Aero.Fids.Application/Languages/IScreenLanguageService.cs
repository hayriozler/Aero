namespace Aero.Fids.Application.Languages;

/// <summary>A language of the airport, with how many catalog texts it still shows in English.</summary>
public sealed record ScreenLanguageSummary(string Code, string Name, bool IsRightToLeft, int Untranslated);

/// <summary>
/// One catalog text in one language, for the translation page. <see cref="English"/> is what the English screens show (for
/// English itself: the built-in wording). <see cref="Text"/> is empty while the language shows that English.
/// </summary>
public sealed record TranslationRow(string Group, string Key, string English, bool Optional, string Text, bool IsHidden)
{
    public bool IsUntranslated => !IsHidden && string.IsNullOrWhiteSpace(Text);
}

public sealed record TranslationEdit(string Key, string? Text, bool IsHidden = false);

/// <summary>The signed-in tenant's languages and their wording, for the admin pages.</summary>
public interface IScreenLanguageService
{
    /// <summary>English first, then by name.</summary>
    Task<IReadOnlyList<ScreenLanguageSummary>> ListAsync(CancellationToken ct);

    Task<string> CreateAsync(string code, string name, bool isRightToLeft, CancellationToken ct);

    Task UpdateAsync(string code, string name, bool isRightToLeft, CancellationToken ct);

    /// <summary>Removes the language and its wording. Not English, and not while the airport or a display client uses it.</summary>
    Task DeleteAsync(string code, CancellationToken ct);

    Task<IReadOnlyList<TranslationRow>> GetTranslationsAsync(string code, CancellationToken ct);

    /// <summary>Saves the texts given; a blank one goes back to English. Texts not given are left as they are.</summary>
    Task SaveTranslationsAsync(string code, IReadOnlyCollection<TranslationEdit> edits, CancellationToken ct);
}
