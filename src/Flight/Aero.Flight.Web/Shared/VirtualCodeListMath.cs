namespace Aero.Flight.Web.Shared;

/// <summary>The sums behind VirtualCodeSelect, kept apart so they can be tested.</summary>
public static class VirtualCodeListMath
{
    /// <summary>Height of the list box: as tall as its rows, but never taller than the limit.</summary>
    public static int ListHeight(int rows, int rowHeight, int maxHeight) =>
        (int)Math.Min(maxHeight, Math.Max(1, (long)rows) * rowHeight);

    /// <summary>The text of a code in the box. A picker without its own text (aircraft, aircraft type) shows the code itself.</summary>
    public static string DisplayOf(string? code, Func<string?, string?>? text) => text?.Invoke(code) ?? code ?? "";

    /// <summary>The row to highlight when the list opens: the current value when nothing was typed, otherwise the first match.</summary>
    public static int StartIndex(IReadOnlyList<string> results, string? value, bool nothingTyped)
    {
        if (!nothingTyped || string.IsNullOrEmpty(value))
            return 0;

        for (var i = 0; i < results.Count; i++)
        {
            if (string.Equals(results[i], value, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return 0;
    }
}
