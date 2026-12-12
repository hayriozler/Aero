using System.Globalization;
using Aero.Scanner.Application.TextMessages.Handlers;
using Aero.Scanner.Domain.Aggregates.Flights;

namespace Aero.Scanner.Application.TextMessages;

/// <summary>
/// The keys of the BRS inbox. The ordering key names a flight on one date, so a message that waits for next week's flight does not
/// hold back today's. A wait key names what is missing; whoever adds that wakes the key.
/// </summary>
public static class InboxKeys
{
    private const int _maxLength = 200;

    /// <summary>Messages of one stream about one flight and departure date are handled in the order they were received.</summary>
    public static string Ordering(string stream, string airlineCode, string flightNumber, DateOnly? flightDay, string flightDate)
    {
        var date = flightDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? flightDate;
        var key = $"{stream}:{Flight(airlineCode, flightNumber)}:{date}";
        return key.Length <= _maxLength ? key : key[.._maxLength];
    }

    /// <summary>
    /// A flight that is missing: <paramref name="direction"/> is the departure or arrival stream name. It has no date, because an
    /// arrival can be on another date than the message names; a wake too many only makes the message wait again.
    /// </summary>
    public static string FlightWait(string direction, string airlineCode, string flightNumber) =>
        $"flight:{direction}:{Flight(airlineCode, flightNumber)}";

    /// <summary>A bag that is missing.</summary>
    public static string BagWait(string tag) => "bag:" + BrsOperations.Trim(tag, BrsOperations.TagLength);

    private static string Flight(string airlineCode, string flightNumber) =>
        (airlineCode + FlightNumbers.Canonical(airlineCode, flightNumber)).ToUpperInvariant();
}
