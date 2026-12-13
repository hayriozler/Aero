using System.Text.RegularExpressions;

namespace Aero.Scanner.Domain.Aggregates.Flights;

/// <summary>
/// The one form the BRS compares flight numbers in: without the airline code, without leading zeros but at least three digits, with the
/// operational suffix letter when there is one: "TK 100", "TK0100" and "100" are all 100; "TK 7" is 007; "0100a" is 100A.
/// Flight systems (Aero Flight stores "TK 100") and messages (.F/TK0100) write the same flight differently, so both sides go through this.
/// </summary>
public static partial class FlightNumbers
{
    /// <summary>The width of the flight number of a departure flight. Messages carry at most four digits and a letter.</summary>
    public const int MaxLength = 5;
    private const int _minDigits = 3;

    /// <summary>Text that is not a flight number (a registration, for example) is only trimmed and put in upper case.</summary>
    public static string Canonical(string airlineCode, string flightNumber)
    {
        var text = flightNumber.Trim().ToUpperInvariant();
        var number = Number().Match(text);
        if (!number.Success)
        {
            // The flight's own airline code first: it says where a code that starts with a digit ("9W123") ends.
            var code = airlineCode.Trim().ToUpperInvariant();
            if (code.Length > 0 && text.StartsWith(code, StringComparison.Ordinal))
                number = Number().Match(text[code.Length..].TrimStart());
            if (!number.Success && Prefixed().Match(text) is { Success: true } prefixed)
                number = Number().Match(prefixed.Groups["number"].Value);
        }

        return number.Success
            ? number.Groups["digits"].Value.TrimStart('0').PadLeft(_minDigits, '0') + number.Groups["suffix"].Value
            : text;
    }

    /// <summary>
    /// True for a stored number that earlier versions may have cut: they kept five characters with the airline code in front, so
    /// "TK 100" became "TK 10".
    /// </summary>
    public static bool MayBeCut(string airlineCode, string flightNumber) =>
        flightNumber.Length >= MaxLength && !IsBareNumber(flightNumber)
        && flightNumber.StartsWith(airlineCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the text is more than a number, as in "TK 100": it starts with an airline code or is not a flight number.</summary>
    public static bool IsBareNumber(string flightNumber) => Number().IsMatch(flightNumber.Trim().ToUpperInvariant());

    [GeneratedRegex("^(?<digits>[0-9]+)(?<suffix>[A-Z]?)$")]
    private static partial Regex Number();

    // A code other than the flight's own: its ICAO code, for example. Two or three characters with a letter among them.
    [GeneratedRegex(@"^(?:(?=[0-9]{0,2}[A-Z])[A-Z0-9]{2,3}\s+|[A-Z]{3}|[A-Z][A-Z0-9]|[0-9][A-Z])(?<number>[0-9]+[A-Z]?)$")]
    private static partial Regex Prefixed();
}
