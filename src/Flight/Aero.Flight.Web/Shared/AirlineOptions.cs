using System.Text.Json;

namespace Aero.Flight.Web.Shared;

public sealed record AirlineOption(string Code, string Label, string? IataCode, string? IcaoCode);

public static class AirlineOptions
{
    public static IReadOnlyList<AirlineOption> FromRows(IEnumerable<IReadOnlyDictionary<string, JsonElement>> rows)
    {
        var options = new List<AirlineOption>();
        foreach (var row in rows)
        {
            var code = Text(row, "code");
            if (code is null)
                continue;

            var name = Text(row, "name") ?? Text(row, "displayName");
            options.Add(new AirlineOption(code, name is null ? code : $"{code} — {name}",
                Text(row, "iataCode"), Text(row, "icaoCode")));
        }

        return options;
    }

    // Code or name matches first, then airlines found only by IATA or ICAO code.
    public static IEnumerable<string> Search(IReadOnlyList<AirlineOption> airlines, string? search, int limit)
    {
        var term = search?.Trim();
        var matches = CodeSelectFilter
            .Apply(airlines.Select(a => new CodeSelectOption(a.Code, a.Label)), term)
            .Select(o => o.Code);

        if (!string.IsNullOrEmpty(term))
        {
            matches = matches.Union(airlines
                .Where(a => string.Equals(a.IataCode, term, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.IcaoCode, term, StringComparison.OrdinalIgnoreCase))
                .Select(a => a.Code));
        }

        return matches.Take(limit);
    }

    private static string? Text(IReadOnlyDictionary<string, JsonElement> row, string field) =>
        row.TryGetValue(field, out var element) && element.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(element.GetString())
            ? element.GetString()
            : null;
}
