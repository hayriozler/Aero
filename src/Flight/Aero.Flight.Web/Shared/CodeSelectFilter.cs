namespace Aero.Flight.Web.Shared;

// What a user types into CodeSelect / CodeMultiSelect narrows the list by code or name.
public static class CodeSelectFilter
{
    // An opened box holds the text of the current value; that is not a search, so the whole list shows.
    public static string? SearchOf(string? text, string? currentText) =>
        string.Equals(text?.Trim(), currentText?.Trim(), StringComparison.OrdinalIgnoreCase) ? null : text;

    /// <summary>
    /// The options whose code or label contains the search text, ignoring case. Exact and prefix code
    /// matches come first; otherwise the list keeps its order. No search text returns everything.
    /// </summary>
    public static IEnumerable<CodeSelectOption> Apply(IEnumerable<CodeSelectOption> options, string? search)
    {
        var term = search?.Trim();
        if (string.IsNullOrEmpty(term))
            return options;

        return options
            .Where(o => o.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || o.Label.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => o.Code.Equals(term, StringComparison.OrdinalIgnoreCase) ? 0
                : o.Code.StartsWith(term, StringComparison.OrdinalIgnoreCase) ? 1
                : 2);
    }
}
