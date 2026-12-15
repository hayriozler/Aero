using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Aero.Flight.Web.Services.Metadatas;

/// <summary>
/// Finds the rows of a lookup table (airports, aircraft, ...) that match what was typed. There is no row
/// limit: the whole list comes back and the dropdown draws only the rows in view. The text of every row
/// is joined once per loaded list, so each keystroke is one string scan per row.
/// Order: exact code, then codes that start with the text, then every other match; the table order is kept inside each group.
/// </summary>
public static class CodeSearch
{
    private const char _separator = '\u0001';
    // A weak table has no collection initializer worth using; it is created empty.
#pragma warning disable IDE0028
    private static readonly ConditionalWeakTable<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>, Index> _indexes = new();
#pragma warning restore IDE0028
    private static readonly string[] _labelFields = ["description", "displayName", "name"];

    public static IReadOnlyList<string> Find(IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> rows, string? search) =>
        Find(rows, search, null);

    /// <summary>Same as <see cref="Find(IReadOnlyList{IReadOnlyDictionary{string, JsonElement}}, string?)"/>, and fills "Code — label" for each returned code.</summary>
    public static IReadOnlyList<string> Find(
        IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> rows, string? search, Dictionary<string, string>? labels)
    {
        var index = _indexes.GetValue(rows, r => new Index(r));
        var term = search?.Trim();
        var result = new List<string>(index.Codes.Length);

        if (string.IsNullOrEmpty(term))
        {
            for (var i = 0; i < index.Codes.Length; i++)
                Add(result, index, i, labels);
            return result;
        }

        List<int> prefix = [];
        List<int> other = [];
        for (var i = 0; i < index.Codes.Length; i++)
        {
            var code = index.Codes[i];
            if (code is null)
                continue;

            if (string.Equals(code, term, StringComparison.OrdinalIgnoreCase))
                Add(result, index, i, labels);
            else if (code.StartsWith(term, StringComparison.OrdinalIgnoreCase))
                prefix.Add(i);
            else if (index.Texts[i].Contains(term, StringComparison.OrdinalIgnoreCase))
                other.Add(i);
        }

        foreach (var i in prefix)
            Add(result, index, i, labels);
        foreach (var i in other)
            Add(result, index, i, labels);
        return result;
    }

    private static void Add(List<string> result, Index index, int i, Dictionary<string, string>? labels)
    {
        var code = index.Codes[i];
        if (code is null)
            return;

        result.Add(code);
        if (labels is not null)
            labels[code] = index.Labels[i];
    }

    private sealed class Index
    {
        public string?[] Codes { get; }
        public string[] Texts { get; }
        public string[] Labels { get; }

        public Index(IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> rows)
        {
            Codes = new string?[rows.Count];
            Texts = new string[rows.Count];
            Labels = new string[rows.Count];
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var code = row.TryGetValue("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                if (string.IsNullOrWhiteSpace(code))
                {
                    Texts[i] = "";
                    Labels[i] = "";
                    continue;
                }

                Codes[i] = code;
                Texts[i] = string.Join(_separator, row.Values.Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()).Where(s => !string.IsNullOrEmpty(s)));
                Labels[i] = Label(row, code);
            }
        }
    }

    // Reference tables spell their display text differently: "description", "name"/"displayName", or only
    // Manufacturer and Model (AircraftType). Try each before falling back to the bare code.
    private static string Label(IReadOnlyDictionary<string, JsonElement> row, string code)
    {
        foreach (var key in _labelFields)
        {
            if (row.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.String)
            {
                var text = element.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                    return $"{code} — {text}";
            }
        }

        if (row.TryGetValue("manufacturer", out var manufacturerElement) && row.TryGetValue("model", out var modelElement))
        {
            var manufacturer = manufacturerElement.ValueKind == JsonValueKind.String ? manufacturerElement.GetString() : null;
            var model = modelElement.ValueKind == JsonValueKind.String ? modelElement.GetString() : null;
            var combined = string.Join(' ', new[] { manufacturer, model }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!string.IsNullOrWhiteSpace(combined))
                return $"{code} — {combined}";
        }

        return code;
    }
}
