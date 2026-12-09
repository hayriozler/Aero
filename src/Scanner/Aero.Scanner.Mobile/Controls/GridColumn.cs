using System.Globalization;

namespace Aero.Scanner.Mobile.Controls;

/// <summary>One column of a <see cref="DataGrid"/>: header text, fixed width and a typed value selector.</summary>
public sealed class GridColumn
{
    public required string Header { get; init; }
    public double Width { get; init; } = 100;
    public TextAlignment Alignment { get; init; } = TextAlignment.Start;
    public string? Format { get; init; }
    internal Func<object, object?> Value { get; init; } = static _ => null;

    /// <summary>Typed factory, so pages never need reflection or binding paths.</summary>
    public static GridColumn Create<T>(
        string header, double width, Func<T, object?> value,
        string? format = null, TextAlignment alignment = TextAlignment.Start) where T : class =>
        new()
        {
            Header = header,
            Width = width,
            Format = format,
            Alignment = alignment,
            Value = row => value((T)row)
        };

    /// <summary>Numeric column: narrower and right aligned.</summary>
    public static GridColumn Number<T>(string header, Func<T, int> value, double width = 56) where T : class =>
        Create<T>(header, width, r => value(r), null, TextAlignment.End);

    internal string Text(object row) => Display(Value(row));

    private string Display(object? value) => value switch
    {
        null => string.Empty,
        IFormattable f when Format is not null => f.ToString(Format, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? string.Empty
    };

    internal static int Compare(object? a, object? b)
    {
        if (a is null) return b is null ? 0 : -1;
        if (b is null) return 1;
        if (a is IComparable c && a.GetType() == b.GetType()) return c.CompareTo(b);
        return string.Compare(a.ToString(), b.ToString(), StringComparison.CurrentCultureIgnoreCase);
    }
}
