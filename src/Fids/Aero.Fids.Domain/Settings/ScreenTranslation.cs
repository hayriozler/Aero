namespace Aero.Fids.Domain.Settings;

/// <summary>
/// The airport's wording of one catalog text in one language. A text without a row shows the English wording. A hidden one is
/// left off the screen, which only <see cref="ScreenText.Optional"/> texts may be. For English the row replaces the built-in wording.
/// </summary>
public sealed class ScreenTranslation
{
    public string LanguageCode { get; private set; } = string.Empty;
    public string Key { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;
    public bool IsHidden { get; private set; }

    private ScreenTranslation() { }

    public static ScreenTranslation Create(string languageCode, string key, string text, bool isHidden = false) =>
        new() { LanguageCode = languageCode, Key = key, Text = text, IsHidden = isHidden };

    public void Update(string text, bool isHidden)
    {
        Text = text;
        IsHidden = isHidden;
    }
}
