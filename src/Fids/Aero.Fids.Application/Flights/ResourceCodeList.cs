using Aero.Fids.Domain.ReferenceData;
using System.Text.RegularExpressions;

namespace Aero.Fids.Application.Flights;

/// <summary>
/// The resource codes of a Flight API list row. The row writes them for people ("101-104, 110", leading zeros dropped
/// in lists), while boards and resource screens need each code as the resource is named.
/// </summary>
public static partial class ResourceCodeList
{
    private const int _longestRange = 200;

    [GeneratedRegex(@"^(\D*)(\d+)(\D*)-(\D*)(\d+)(\D*)$")]
    private static partial Regex Range();

    [GeneratedRegex(@"^(\D*)(\d+)(\D*)$")]
    private static partial Regex Numbered();

    public static IReadOnlyList<string> Parse(string? value, IReadOnlyList<ResourceInfo> known) =>
        [.. (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(token => Expand(token, known))];

    private static IEnumerable<string> Expand(string token, IReadOnlyList<ResourceInfo> known)
    {
        if (known.Any(r => string.Equals(r.Code, token, StringComparison.OrdinalIgnoreCase)))
            return [token];

        var range = Range().Match(token);
        if (range.Success
            && range.Groups[1].Value == range.Groups[4].Value && range.Groups[3].Value == range.Groups[6].Value
            && int.TryParse(range.Groups[2].Value, out var first) && int.TryParse(range.Groups[5].Value, out var last)
            && last > first && last - first < _longestRange)
        {
            var (prefix, suffix) = (range.Groups[1].Value, range.Groups[3].Value);
            return Enumerable.Range(first, last - first + 1).Select(n => NameOf($"{prefix}{n}{suffix}", known));
        }

        return [NameOf(token, known)];
    }

    // "8" is the resource "08" when there is no resource "8".
    private static string NameOf(string code, IReadOnlyList<ResourceInfo> known) =>
        known.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase))?.Code
        ?? known.FirstOrDefault(r => SameNumber(r.Code, code))?.Code
        ?? code;

    private static bool SameNumber(string a, string b)
    {
        var x = Numbered().Match(a);
        var y = Numbered().Match(b);
        return x.Success && y.Success
            && string.Equals(x.Groups[1].Value, y.Groups[1].Value, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Groups[3].Value, y.Groups[3].Value, StringComparison.OrdinalIgnoreCase)
            && x.Groups[2].Value.TrimStart('0') == y.Groups[2].Value.TrimStart('0');
    }
}
