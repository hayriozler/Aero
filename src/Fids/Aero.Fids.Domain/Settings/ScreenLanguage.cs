using System.Text.RegularExpressions;

namespace Aero.Fids.Domain.Settings;

/// <summary>A language the airport's screens can be shown in: its code (en, tr, ar, pt-br), its own name and its writing direction.</summary>
public sealed partial class ScreenLanguage
{
    public const int MaxCodeLength = 10;
    public const int MaxNameLength = 50;

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsRightToLeft { get; private set; }

    private ScreenLanguage() { }

    public static ScreenLanguage Create(string code, string name, bool isRightToLeft) =>
        new() { Code = code, Name = name, IsRightToLeft = isRightToLeft };

    public void Update(string name, bool isRightToLeft)
    {
        Name = name;
        IsRightToLeft = isRightToLeft;
    }

    /// <summary>The stored form of a code ("TR_tr " is "tr-tr"); null when it is not a language code.</summary>
    public static string? NormalizeCode(string? code)
    {
        var normalized = code?.Trim().Replace('_', '-').ToLowerInvariant();
        return normalized is { Length: > 0 and <= MaxCodeLength } && CodePattern().IsMatch(normalized) ? normalized : null;
    }

    [GeneratedRegex("^[a-z]{2,3}(-[a-z0-9]{2,8})?$")]
    private static partial Regex CodePattern();
}
