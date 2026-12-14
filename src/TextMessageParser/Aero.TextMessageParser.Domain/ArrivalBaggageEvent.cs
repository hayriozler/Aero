using System.Text.Json;

namespace Aero.TextMessageParser.Domain;

/// <summary>What one message said about one inbound bag. The same shape as <see cref="DepartureBaggageEvent"/>, in the arrival side's own table.</summary>
public sealed class ArrivalBaggageEvent
{
    private ArrivalBaggageEvent() { }

    public long Id { get; private set; }
    public string TagNumber { get; private set; } = null!;
    /// <summary>BSM, BSMCHG, BSMDEL or BPM.</summary>
    public string MessageType { get; private set; } = null!;
    public long TextMessageId { get; private set; }
    public DateTime EventTimeUtc { get; private set; }
    public int PartNumber { get; private set; }
    /// <summary>False only on events from before the order check was removed: a newer message had already been applied. Not published, except a BPM.</summary>
    public bool Applied { get; private set; }
    public char? AckRequest { get; private set; }
    public char? SourceIndicator { get; private set; }
    /// <summary>The arrival airport (.V).</summary>
    public string SourceAirport { get; private set; } = string.Empty;
    /// <summary>The inbound flight (.I).</summary>
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    /// <summary>The boarding airport of the inbound flight (.I).</summary>
    public string? Origin { get; private set; }
    /// <summary>JSON of <see cref="ArrivalBaggageEventData"/>.</summary>
    public string Data { get; private set; } = "{}";
    public DateTime CreatedAtUtc { get; private set; }
    public bool IsConsumed { get; private set; }
    public DateTime? ConsumedAt { get; private set; }

    public static ArrivalBaggageEvent Create(long textMessageId, string messageType, string tagNumber,
        DateTime eventTimeUtc, int partNumber, char? ackRequest, char? sourceIndicator, string sourceAirport,
        string airlineCode, string flightNumber, string flightDate, DateOnly? flightDay, string? origin, ArrivalBaggageEventData data) =>
        new()
        {
            TextMessageId = textMessageId,
            MessageType = messageType,
            TagNumber = tagNumber,
            EventTimeUtc = eventTimeUtc,
            PartNumber = partNumber,
            Applied = true,
            AckRequest = ackRequest,
            SourceIndicator = sourceIndicator,
            SourceAirport = sourceAirport,
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            FlightDay = flightDay,
            Origin = string.IsNullOrEmpty(origin) ? null : origin,
            Data = JsonSerializer.Serialize(data, BaggageEventData.JsonOptions),
            CreatedAtUtc = DateTime.UtcNow
        };

    public ArrivalBaggageEventData ReadData() =>
        JsonSerializer.Deserialize<ArrivalBaggageEventData>(Data, BaggageEventData.JsonOptions) ?? new ArrivalBaggageEventData();

    public void MarkConsumed(DateTime consumedAtUtc)
    {
        IsConsumed = true;
        ConsumedAt = consumedAtUtc;
    }
}

/// <summary>The parsed detail of an arrival bag event, stored as JSON (camelCase, same options as <see cref="BaggageEventData"/>).</summary>
public sealed record ArrivalBaggageEventData
{
    public string? PnrAddress { get; init; }
    /// <summary>Every .I element of the message, in order; the bag row belongs to the last one.</summary>
    public List<EventInbound> Inbounds { get; init; } = [];
    public EventPassenger? Passenger { get; init; }
    public EventWeight? Weight { get; init; }
    /// <summary>BPM only: .J, .U, .B and .Q as parsed.</summary>
    public EventProcessing? Processing { get; init; }
    /// <summary>BPM only: what the message says about the bag of this event.</summary>
    public EventTag? Tag { get; init; }
}

