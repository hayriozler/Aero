using Aero.Fids.Domain.Boards;

namespace Aero.Fids.Domain.Settings;

/// <summary>The language a screen shows. <see cref="Pinned"/> screens asked for it, so rotation leaves them alone.</summary>
public sealed record ScreenLanguageChoice(string Language, bool RightToLeft, bool Pinned, IReadOnlyDictionary<string, string> Texts);

/// <summary>One airport's languages, wording and language settings, as stored at one moment.</summary>
public sealed class TenantScreenLanguages
{
    private readonly Dictionary<string, ScreenLanguage> _languages;
    private readonly ILookup<string, ScreenTranslation> _translations;
    private readonly string _defaultLanguage;
    private readonly IReadOnlyList<string> _rotating;
    private readonly int _seconds;
    private LanguageTexts? _allTexts;

    public TenantScreenLanguages(
        IEnumerable<ScreenLanguage> languages, IEnumerable<ScreenTranslation> translations, string? defaultLanguage, LanguageRotation rotation)
    {
        _languages = languages.ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);
        // English is the fallback of everything, so it exists even in a database that has not been seeded.
        _languages.TryAdd(ScreenTexts.DefaultLanguage, ScreenLanguage.Create(ScreenTexts.DefaultLanguage, "English", false));
        _translations = translations.ToLookup(t => t.LanguageCode, StringComparer.OrdinalIgnoreCase);
        _defaultLanguage = Match(defaultLanguage) ?? ScreenTexts.DefaultLanguage;
        _rotating = rotation.Enabled ? [.. rotation.Languages.Select(Match).OfType<string>().Distinct()] : [];
        _seconds = Math.Clamp(rotation.Seconds, LanguageRotation.MinSeconds, LanguageRotation.MaxSeconds);
    }

    /// <summary>The airport's language for a code such as "de", "DE" or "de-DE"; null when it is blank or not a language here.</summary>
    public string? Match(string? code)
    {
        if (ScreenLanguage.NormalizeCode(code) is not { } normalized)
            return null;
        if (_languages.TryGetValue(normalized, out var exact))
            return exact.Code;
        return _languages.TryGetValue(normalized.Split('-')[0], out var primary) ? primary.Code : null;
    }

    /// <summary>
    /// The language of the screens that did not ask for one: the one rotation is on at this moment, else the default. It follows
    /// from the time alone, so every screen and every server agrees on it, also a screen that connects halfway.
    /// </summary>
    public string CurrentLanguage(DateTimeOffset now) =>
        _rotating.Count == 0 ? _defaultLanguage : _rotating[(int)(now.ToUnixTimeSeconds() / _seconds % _rotating.Count)];

    /// <summary>
    /// The language of one screen: the one its address asks for, else its display client's, both of which it keeps; else
    /// <see cref="CurrentLanguage"/>.
    /// </summary>
    public ScreenLanguageChoice Resolve(string? requested, string? clientLanguage, DateTimeOffset now)
    {
        var own = Match(requested) ?? Match(clientLanguage);
        return Choose(own ?? CurrentLanguage(now), pinned: own is not null);
    }

    public ScreenLanguageChoice Choose(string language, bool pinned = false)
    {
        var code = Match(language) ?? ScreenTexts.DefaultLanguage;
        return new(code, _languages[code].IsRightToLeft, pinned, TextsFor(code));
    }

    /// <summary>The wording and direction of every language, as a screen caches it.</summary>
    public LanguageTexts AllTexts => _allTexts ??= new(_languages.Values
        .OrderBy(l => l.Code, StringComparer.Ordinal)
        .ToDictionary(l => l.Code, l => new LanguageWording(l.IsRightToLeft, TextsFor(l.Code))));

    /// <summary>
    /// The complete set of texts of a language: its own wording over what the English screens show, which is the airport's
    /// English over the built-in one. A hidden text is empty.
    /// </summary>
    public IReadOnlyDictionary<string, string> TextsFor(string language)
    {
        var texts = new Dictionary<string, string>(ScreenTexts.Defaults);
        Apply(texts, ScreenTexts.DefaultLanguage);
        if (Match(language) is { } code && code != ScreenTexts.DefaultLanguage)
            Apply(texts, code);
        return texts;
    }

    private void Apply(Dictionary<string, string> texts, string language)
    {
        foreach (var translation in _translations[language])
        {
            if (ScreenTexts.Find(translation.Key) is not { } entry)
                continue;
            if (translation.IsHidden && entry.Optional)
                texts[entry.Key] = "";
            else if (!string.IsNullOrWhiteSpace(translation.Text))
                texts[entry.Key] = translation.Text;
        }
    }
}
