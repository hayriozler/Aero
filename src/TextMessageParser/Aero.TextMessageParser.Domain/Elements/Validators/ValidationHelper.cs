namespace Aero.TextMessageParser.Domain.Elements.Validators;

/// <summary>
/// Span-only validation helpers — no string allocations.
/// </summary>
public static class ValidationHelper
{
    // February allows 29: the IATA date carries no year.
    private static readonly int[] _daysInMonth = [31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

    private static bool IsAsciiUpper(char c) => c is >= 'A' and <= 'Z';

    public static bool ValidateAirlineFlightNumber(ReadOnlyMemory<char> airlineFlightNumberValue, out int airlineLength)
    {
        airlineLength = 0;
        if (airlineFlightNumberValue.Length < 3 || airlineFlightNumberValue.Length > 8) return false;

        var span = airlineFlightNumberValue.Span;
        airlineLength = char.IsDigit(span[2]) ? 2 : 3;

        if (!IsAirlineDesignator(span[..airlineLength])) return false;

        var flightSpan = airlineFlightNumberValue[airlineLength..].Span;
        if (!flightSpan.IsEmpty && char.IsLetter(flightSpan[^1]))
            flightSpan = flightSpan[..^1];
        if (flightSpan.Length < 1 || flightSpan.Length > 4) return false;
        foreach (var c in flightSpan)
            if (!char.IsDigit(c)) return false;
        return true;
    }

    public static bool IsAirlineDesignator(ReadOnlySpan<char> airline)
    {
        if (airline.Length == 3)
            return char.IsLetter(airline[0]) && char.IsLetter(airline[1]) && char.IsLetter(airline[2]);
        if (airline.Length != 2) return false;
        var hasLetter = char.IsLetter(airline[0]) || char.IsLetter(airline[1]);
        return hasLetter && char.IsLetterOrDigit(airline[0]) && char.IsLetterOrDigit(airline[1]);
    }

    public static bool ValidateIataDate(ReadOnlyMemory<char> iataDateValue)
    {
        if (iataDateValue.Length != 5) return false;
        var span = iataDateValue.Span;
        if (!IsAsciiDigit(span[0]) || !IsAsciiDigit(span[1])) return false;
        var day = (span[0] - '0') * 10 + (span[1] - '0');
        var month = Array.IndexOf(Consts.ValidMonths, span.Slice(2, 3).ToString());
        if (month < 0) return false;
        return day >= 1 && day <= _daysInMonth[month];
    }

    public static bool ValidateAirportCode(ReadOnlyMemory<char> airportCodeValue)
    {
        if (airportCodeValue.Length != 3) return false;
        var span = airportCodeValue.Span;
        return IsAsciiUpper(span[0]) && IsAsciiUpper(span[1]) && IsAsciiUpper(span[2]);
    }
}
