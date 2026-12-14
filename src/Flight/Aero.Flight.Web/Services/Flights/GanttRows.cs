using System.Text.Json;

namespace Aero.Flight.Web.Services.Flights;

public static class GanttRows
{
    // Resources of another terminal get no row. One without a terminal (every park position) stays.
    public static IEnumerable<string> ResourceCodes(IEnumerable<IReadOnlyDictionary<string, JsonElement>> resources, IReadOnlyList<string>? terminalCodes)
    {
        foreach (var resource in resources)
        {
            if (!resource.TryGetValue("code", out var code) || code.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(code.GetString()))
                continue;

            var terminal = resource.TryGetValue("terminalCode", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (terminalCodes is { Count: > 0 } && !string.IsNullOrWhiteSpace(terminal) && !terminalCodes.Contains(terminal, StringComparer.OrdinalIgnoreCase))
                continue;

            yield return code.GetString()!;
        }
    }
}
