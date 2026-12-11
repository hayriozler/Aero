namespace Aero.TextMessageParser.Domain;

/// <summary>
/// What one BCM said about one flight: FOM (open), FCM (close) or DBM (delete baggage, history only). The same shape as
/// <see cref="DepartureBaggageEvent"/>; a consumer reads the unconsumed, applied ones in id order and acknowledges them.
/// </summary>
public sealed class DepartureFlightEvent
{
    private DepartureFlightEvent() { }

    public long Id { get; private set; }
    public long? ParsedDepartureFlightId { get; private set; }
    public ParsedDepartureFlight? Flight { get; private set; }
    /// <summary>FOM, FCM or DBM.</summary>
    public string MessageType { get; private set; } = null!;
    public long TextMessageId { get; private set; }
    public DateTime EventTimeUtc { get; private set; }
    public int PartNumber { get; private set; }
    /// <summary>False when a newer message had already been applied to the flight: the event is history only.</summary>
    public bool Applied { get; private set; }
    public char? AckRequest { get; private set; }
    public char? SourceIndicator { get; private set; }
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    public string Airport { get; private set; } = string.Empty;
    /// <summary>The destination of the .F element of this message (IATA airport code), null when the message had none.</summary>
    public string? Destination { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public bool IsConsumed { get; private set; }
    public DateTime? ConsumedAt { get; private set; }

    public static DepartureFlightEvent Create(long textMessageId, string messageType, ParsedDepartureFlight? flight, DateTime eventTimeUtc,
        int partNumber, bool applied, char? ackRequest, char? sourceIndicator, string airlineCode, string flightNumber,
        string flightDate, string airport, string? destination = null) =>
        new()
        {
            TextMessageId = textMessageId,
            MessageType = messageType,
            Flight = flight,
            EventTimeUtc = eventTimeUtc,
            PartNumber = partNumber,
            Applied = applied,
            AckRequest = ackRequest,
            SourceIndicator = sourceIndicator,
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            Airport = airport,
            Destination = destination,
            CreatedAtUtc = DateTime.UtcNow
        };

    public void MarkConsumed(DateTime consumedAtUtc)
    {
        IsConsumed = true;
        ConsumedAt = consumedAtUtc;
    }
}
