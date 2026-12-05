using System.Text.RegularExpressions;

namespace Aero.Flight.Application.Settings;

public static partial class SettingValidator
{
    public const int MaxNameLength = 100;
    public const int MaxValueLength = 500;
    public const int MaxDescriptionLength = 500;

    public static readonly IReadOnlyList<string> Types = ["string", "int", "bool", "color"];

    [GeneratedRegex("^(#[0-9a-fA-F]{3,8}|[a-zA-Z]{3,20})$")]
    private static partial Regex ColorPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
    private static partial Regex NamePattern();

    public static bool IsValidColor(string? value) => value is { Length: > 0 } && ColorPattern().IsMatch(value.Trim());

    public static string? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "A name is required.";
        if (name.Length > MaxNameLength)
            return $"The name can be at most {MaxNameLength} characters.";
        return NamePattern().IsMatch(name) ? null : "Use letters, digits, dots, dashes and underscores, for example Gantt.Resource.OpenColor.";
    }

    public static string? ValidateType(string? configType, string? currentType = null)
    {
        if (configType is null || Types.Contains(configType, StringComparer.OrdinalIgnoreCase))
            return null;
        return string.Equals(configType, currentType, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"The type must be one of: {string.Join(", ", Types)}.";
    }

    public static string? ValidateValue(string? configType, string? value)
    {
        if (value is null)
            return "A value is required.";
        if (value.Length > MaxValueLength)
            return $"The value can be at most {MaxValueLength} characters.";

        return configType?.ToLowerInvariant() switch
        {
            "color" when !IsValidColor(value) => "Use a hex color such as #16a34a, or a color name such as green.",
            "bool" when !bool.TryParse(value, out _) => "Use true or false.",
            "int" when !int.TryParse(value, out _) => "Use a whole number.",
            _ => null,
        };
    }

    public static string? ValidateDescription(string? description) =>
        description is { Length: > MaxDescriptionLength } ? $"The description can be at most {MaxDescriptionLength} characters." : null;
}
