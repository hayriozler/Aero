using System.Text.RegularExpressions;
using Aero.Shared.Application.Managers;

namespace Aero.Flight.Application.Resources;

public sealed record GanttColors(string Open, string Closed, string Other)
{
    public const string OpenKey = "Gantt.Resource.OpenColor";
    public const string ClosedKey = "Gantt.Resource.ClosedColor";
    public const string OtherKey = "Gantt.Resource.OtherColor";

    private static readonly Regex _pattern = new("^(#[0-9a-fA-F]{3,8}|[a-zA-Z]{3,20})$", RegexOptions.Compiled);

    public static async Task<GanttColors> LoadAsync(IAeroConfigManager aeroConfig, CancellationToken ct) => new(
        await ColorAsync(aeroConfig, OpenKey, "#16a34a", ct),
        await ColorAsync(aeroConfig, ClosedKey, "#dc2626", ct),
        await ColorAsync(aeroConfig, OtherKey, "#64748b", ct));

    // The value ends up in a style attribute, so only a hex color or a color name is accepted.
    private static async Task<string> ColorAsync(IAeroConfigManager aeroConfig, string name, string fallback, CancellationToken ct)
    {
        var value = (await aeroConfig.GetAsync(name, ct))?.Trim();
        return value is { Length: > 0 } && _pattern.IsMatch(value) ? value : fallback;
    }
}
