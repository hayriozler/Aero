using System.Text.RegularExpressions;

namespace Aero.Fids.Domain.Settings;

/// <summary>The colour of each remark tone on the screens. Admins change them in Settings; these are the defaults.</summary>
public static partial class RemarkColors
{
    public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>
    {
        ["ok"] = "#0f7a3d",
        ["info"] = "#1d5fc4",
        ["warn"] = "#b45309",
        ["alert"] = "#c81e1e",
        ["muted"] = "#4f6380",
    };

    /// <summary>Only #rgb and #rrggbb are accepted: the value goes into a CSS variable on every screen.</summary>
    public static bool IsValid(string? color) => color is not null && HexColor().IsMatch(color);

    [GeneratedRegex("^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColor();
}
