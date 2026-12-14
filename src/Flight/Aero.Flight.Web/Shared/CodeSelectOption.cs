using System.Text.Json;

namespace Aero.Flight.Web.Shared;

public sealed record CodeSelectOption(string Code, string Label)
{
    public static IEnumerable<CodeSelectOption> FromCodes(IEnumerable<string> codes) =>
        codes.Select(code => new CodeSelectOption(code, code));

    // Reference data rows, labelled "code — description".
    public static List<CodeSelectOption> FromRows(IEnumerable<IReadOnlyDictionary<string, JsonElement>> rows)
    {
        var options = new List<CodeSelectOption>();
        foreach (var row in rows)
        {
            if (TextOf(row, "code") is not { } code)
                continue;

            options.Add(new CodeSelectOption(code, TextOf(row, "description") is { } description ? $"{code} — {description}" : code));
        }

        return options;
    }

    private static string? TextOf(IReadOnlyDictionary<string, JsonElement> row, string name) =>
        row.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;
}
