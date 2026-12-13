namespace Aero.TextMessageParser.Domain;

public static class FlightState
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";
}

/// <summary>
/// The current baggage state of one flight at one airport, built from the BCM FOM (flight open) and BCM FCM (flight closed)
/// messages. One row per airline + flight number + date + airport (unique index). The destination is not part of the key: a flight
/// can have several (multi-sector or multi-leg), kept in <see cref="Destinations"/>. What happened, message by message, is in
/// <see cref="DepartureFlightEvent"/>.
/// </summary>
public sealed class ParsedDepartureFlight
{
    private ParsedDepartureFlight() { }

    public long Id { get; private set; }
    public string AirlineCode { get; private set; } = null!;
    public string FlightNumber { get; private set; } = null!;
    /// <summary>The IATA date of the .F element (for example 12NOV).</summary>
    public string FlightDate { get; private set; } = null!;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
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

    private readonly List<ParsedDepartureFlightDestination> _destinations = [];
    /// <summary>The destinations the BCM messages named for this flight, in the order they were first seen. The source of truth.</summary>
    public IReadOnlyList<ParsedDepartureFlightDestination> Destinations => _destinations;

    /// <summary>The next sector airport: the first of <see cref="Destinations"/>. Null while no message named a destination.</summary>
    public string? NextDestination { get; private set; }
    /// <summary>The last airport of the routing: the last of <see cref="Destinations"/>. Equal to <see cref="NextDestination"/> for a single-destination flight.</summary>
    public string? FinalDestination { get; private set; }

    /// <summary>
    /// Records a destination from a message. Idempotent: a destination already known is left as it is (no duplicate, no change of
    /// its sequence), so a repeated or older message cannot reorder the list. NextDestination and FinalDestination follow the list. Returns the new row, or null when nothing was added.
    /// </summary>
    public ParsedDepartureFlightDestination? AddDestination(string? airport, long textMessageId)
    {
        if (string.IsNullOrWhiteSpace(airport))
            return null;
        airport = airport.Trim().ToUpperInvariant();
        if (_destinations.Any(d => d.Airport == airport))
            return null;
        var destination = ParsedDepartureFlightDestination.Create(airport, _destinations.Count == 0 ? 1 : _destinations.Max(d => d.Sequence) + 1, textMessageId);
        _destinations.Add(destination);
        // Derived from the ordered list on every change, so the two columns can never disagree with it. Sequences only grow, so a
        // late message can move the final destination but never the next one once it is set.
        NextDestination = _destinations.MinBy(d => d.Sequence)!.Airport;
        FinalDestination = _destinations.MaxBy(d => d.Sequence)!.Airport;
        return destination;
    }

    public static ParsedDepartureFlight Create(string airlineCode, string flightNumber, string flightDate, DateOnly? flightDay, string airport,
        long textMessageId, DateTime messageAtUtc, int partNumber) =>
        new()
        {
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            FlightDay = flightDay,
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
