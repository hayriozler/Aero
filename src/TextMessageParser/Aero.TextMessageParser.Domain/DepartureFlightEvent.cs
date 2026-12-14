namespace Aero.TextMessageParser.Domain;

/// <summary>
/// What one BCM said about one flight: FOM (open), FCM (close) or DBM (delete baggage, history only). The same shape as
/// <see cref="DepartureBaggageEvent"/>; they are published to the broker in id order.
/// </summary>
public sealed class DepartureFlightEvent
{
    private DepartureFlightEvent() { }

    public long Id { get; private set; }
    /// <summary>FOM, FCM or DBM.</summary>
    public string MessageType { get; private set; } = null!;
    public long TextMessageId { get; private set; }
    public DateTime EventTimeUtc { get; private set; }
    public int PartNumber { get; private set; }
    /// <summary>False only on events from before the order check was removed: a newer message had already been applied. Not published.</summary>
    public bool Applied { get; private set; }
    public char? AckRequest { get; private set; }
    public char? SourceIndicator { get; private set; }
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    public string Airport { get; private set; } = string.Empty;
    /// <summary>The destination of the .F element of this message (IATA airport code), null when the message had none.</summary>
    public string? Destination { get; private set; }
    /// <summary>
    /// Every destination the FOM and FCM messages of this flight had named up to this event, in the order first seen: the first is
    /// the next sector airport, the last the final one (multi-sector flights). Empty while no message named one.
    /// </summary>
    public List<string> Destinations { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public bool IsConsumed { get; private set; }
    public DateTime? ConsumedAt { get; private set; }

    public static DepartureFlightEvent Create(long textMessageId, string messageType, DateTime eventTimeUtc,
        int partNumber, char? ackRequest, char? sourceIndicator, string airlineCode, string flightNumber,
        string flightDate, DateOnly? flightDay, string airport, string? destination, List<string> destinations) =>
        new()
        {
            TextMessageId = textMessageId,
            MessageType = messageType,
            EventTimeUtc = eventTimeUtc,
            PartNumber = partNumber,
            Applied = true,
            AckRequest = ackRequest,
            SourceIndicator = sourceIndicator,
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            FlightDay = flightDay,
            Airport = airport,
            Destination = destination,
            Destinations = destinations,
            CreatedAtUtc = DateTime.UtcNow
        };

    public void MarkConsumed(DateTime consumedAtUtc)
    {
        IsConsumed = true;
        ConsumedAt = consumedAtUtc;
    }
}
