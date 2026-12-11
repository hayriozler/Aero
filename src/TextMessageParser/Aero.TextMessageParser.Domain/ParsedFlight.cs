namespace Aero.TextMessageParser.Domain;

public static class FlightState
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";
}

/// <summary>
/// The current baggage state of one flight at one airport, built from the BCM FOM (flight open) and BCM FCM (flight closed)
/// messages. One row per airline + flight number + date + airport (unique index). What happened, message by message, is in
/// <see cref="FlightEvent"/>.
/// </summary>
public sealed class ParsedFlight
{
    private ParsedFlight() { }

    public long Id { get; private set; }
    public string AirlineCode { get; private set; } = null!;
    public string FlightNumber { get; private set; } = null!;
    /// <summary>The IATA date of the .F element (for example 12NOV).</summary>
    public string FlightDate { get; private set; } = null!;
    /// <summary>The airport of the .V element, the station that sent the message.</summary>
    public string Airport { get; private set; } = null!;

    /// <summary>OPEN or CLOSED, see <see cref="FlightState"/>.</summary>
    public string State { get; private set; } = FlightState.Open;
    public DateTime StateChangedAtUtc { get; private set; }
    /// <summary>Time of the latest FOM applied, null while the flight has only been closed.</summary>
    public DateTime? OpenedAtUtc { get; private set; }
    /// <summary>Time of the latest FCM applied, null while the flight has only been opened.</summary>
    public DateTime? ClosedAtUtc { get; private set; }

    public long LastTextMessageId { get; private set; }
    /// <summary>Message time and .V part number of the last message applied: the order key, see <see cref="IsNewerOrSame"/>.</summary>
    public DateTime LastMessageAtUtc { get; private set; }
    public int LastPartNumber { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public static string BuildKey(string airlineCode, string flightNumber, string flightDate, string airport) =>
        $"{airlineCode}{flightNumber}/{flightDate}/{airport}";

    public static ParsedFlight Create(string airlineCode, string flightNumber, string flightDate, string airport,
        long textMessageId, DateTime messageAtUtc, int partNumber) =>
        new()
        {
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            Airport = airport,
            LastTextMessageId = textMessageId,
            LastMessageAtUtc = messageAtUtc,
            LastPartNumber = partNumber,
            StateChangedAtUtc = messageAtUtc,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

    /// <summary>
    /// True when a message with this key may change the flight: it is not older than the last message applied (message time,
    /// then part number, then text message id). An older FOM can therefore not reopen a flight a newer FCM closed.
    /// </summary>
    public bool IsNewerOrSame(DateTime messageAtUtc, int partNumber, long textMessageId) =>
        (messageAtUtc, partNumber, textMessageId).CompareTo((LastMessageAtUtc, LastPartNumber, LastTextMessageId)) >= 0;

    /// <summary>Applies a FOM or FCM. The caller has checked <see cref="IsNewerOrSame"/> (a new flight always passes).</summary>
    public void Apply(string state, DateTime messageAtUtc, int partNumber, long textMessageId)
    {
        if (State != state)
            StateChangedAtUtc = messageAtUtc;
        State = state;
        if (state == FlightState.Open)
            OpenedAtUtc = messageAtUtc;
        else
            ClosedAtUtc = messageAtUtc;
        LastMessageAtUtc = messageAtUtc;
        LastPartNumber = partNumber;
        LastTextMessageId = textMessageId;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
