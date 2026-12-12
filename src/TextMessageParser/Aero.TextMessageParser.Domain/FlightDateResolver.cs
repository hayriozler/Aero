namespace Aero.TextMessageParser.Domain;

/// <summary>
/// Gives the IATA date of a message (ddMMM, for example 12NOV), which has no year, the year it belongs to: of the valid dates in
/// the year before, of and after the receipt, the one nearest to the receipt date (UTC); the later one when two are equally near.
/// The SQL backfill of the ParsedFlightDay migration applies the same rule; a change here does not change rows already stored.
/// </summary>
public static class FlightDateResolver
{
    /// <summary>The full date, or null when the text is not a ddMMM date of one of the three years (29FEB away from a leap year).</summary>
    public static DateOnly? Resolve(string? flightDate, DateTime receivedAtUtc)
    {
        if (flightDate is not { Length: 5 } || !char.IsAsciiDigit(flightDate[0]) || !char.IsAsciiDigit(flightDate[1]))
            return null;
        var day = (flightDate[0] - '0') * 10 + (flightDate[1] - '0');
        var month = Array.IndexOf(Consts.ValidMonths, flightDate[2..]) + 1;
        if (month == 0 || day == 0)
            return null;

        var received = DateOnly.FromDateTime(receivedAtUtc);
        DateOnly? nearest = null;
        var nearestDistance = int.MaxValue;
        // Latest year first, so that it wins a tie.
        for (var year = received.Year + 1; year >= received.Year - 1; year--)
        {
            if (day > DateTime.DaysInMonth(year, month))
                continue;
            var candidate = new DateOnly(year, month, day);
            var distance = Math.Abs(candidate.DayNumber - received.DayNumber);
            if (distance < nearestDistance)
                (nearest, nearestDistance) = (candidate, distance);
        }
        return nearest;
    }
}
