namespace Aero.Flight.Web.Shared;

// A multi-select filter whose first entry, "All", stands for no filter.
public static class AllSelection
{
    public const string All = "All";

    // The country type "A" (All) is a reference data row of the same meaning; the filters offer only their own All.
    public static List<T> WithoutAllCountryType<T>(IEnumerable<T> options, Func<T, string> code) =>
        [.. options.Where(o => !string.Equals(code(o), "A", StringComparison.OrdinalIgnoreCase))];

    public static List<string> From(IReadOnlyList<string>? values) => values is { Count: > 0 } ? [.. values] : [All];

    public static List<string>? ToFilter(IReadOnlyCollection<string> selected) => selected.Contains(All) ? null : [.. selected];

    // Picking "All" drops the rest, picking another entry drops "All", and nothing picked is "All" again.
    public static List<string> Normalize(IReadOnlyCollection<string> current, IEnumerable<string> picked)
    {
        var selection = picked.ToList();
        if (selection.Count == 0)
            return [All];
        if (selection.Contains(All) && selection.Count > 1)
            return current.Contains(All) ? [.. selection.Where(s => s != All)] : [All];

        return selection;
    }
}
