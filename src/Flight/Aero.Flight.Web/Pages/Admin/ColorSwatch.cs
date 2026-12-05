namespace Aero.Flight.Web.Pages.Admin;

public static class ColorSwatch
{
    private static readonly string[] _themeColors = ["primary", "secondary", "tertiary", "info", "success", "warning", "error", "dark"];

    public static string Of(string? value)
    {
        var v = value?.Trim() ?? "";
        if (v.Length == 0)
            return "transparent";

        if (v[0] == '#')
            return v.Skip(1).All(Uri.IsHexDigit) && v.Length is 4 or 5 or 7 or 9 ? v : "transparent";

        if (!v.All(char.IsAsciiLetter))
            return "transparent";

        var name = v.ToLowerInvariant();
        return name == "default" ? "var(--mud-palette-action-default)"
            : _themeColors.Contains(name) ? $"var(--mud-palette-{name})"
            : name;
    }
}
