using System.Text.Json;

namespace Aero.TextMessageParser.Domain;

/// <summary>
/// What one message said about one bag (or about a flight, for a BCM). Replaces the old row per parsed message: a message that
/// is received again never gets here a second time, because the text message itself is de-duplicated first.
/// </summary>
public sealed class DepartureBaggageEvent
{
    private DepartureBaggageEvent() { }

    public long Id { get; private set; }
    public long? ParsedDepartureBaggageId { get; private set; }
    public ParsedDepartureBaggage? Baggage { get; private set; }
    public string? TagNumber { get; private set; }
    public string MessageType { get; private set; } = null!;
    public long TextMessageId { get; private set; }
    public DateTime EventTimeUtc { get; private set; }
    public int PartNumber { get; private set; }
    /// <summary>False when a newer message had already been applied to the bag: the event is history only.</summary>
    public bool Applied { get; private set; }
    public char? AckRequest { get; private set; }
    public char? SourceIndicator { get; private set; }
    public string SourceAirport { get; private set; } = string.Empty;
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    public string? Destination { get; private set; }
    /// <summary>JSON of <see cref="BaggageEventData"/>.</summary>
    public string Data { get; private set; } = "{}";
    public DateTime CreatedAtUtc { get; private set; }
    public bool IsConsumed { get; private set; }
    public DateTime? ConsumedAt { get; private set; }

    public static DepartureBaggageEvent Create(long textMessageId, string messageType, string? tagNumber, ParsedDepartureBaggage? baggage,
        DateTime eventTimeUtc, int partNumber, bool applied, char? ackRequest, char? sourceIndicator, string sourceAirport,
        string airlineCode, string flightNumber, string flightDate, DateOnly? flightDay, string? destination, BaggageEventData data) =>
        new()
        {
            TextMessageId = textMessageId,
            MessageType = messageType,
            TagNumber = tagNumber,
            Baggage = baggage,
            EventTimeUtc = eventTimeUtc,
            PartNumber = partNumber,
            Applied = applied,
            AckRequest = ackRequest,
            SourceIndicator = sourceIndicator,
            SourceAirport = sourceAirport,
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            FlightDay = flightDay,
            Destination = string.IsNullOrEmpty(destination) ? null : destination,
            Data = JsonSerializer.Serialize(data, BaggageEventData.JsonOptions),
            CreatedAtUtc = DateTime.UtcNow
        };

    public BaggageEventData ReadData() =>
        JsonSerializer.Deserialize<BaggageEventData>(Data, BaggageEventData.JsonOptions) ?? new BaggageEventData();

    public void MarkConsumed(DateTime consumedAtUtc)
    {
        IsConsumed = true;
        ConsumedAt = consumedAtUtc;
    }
}

/// <summary>The parsed detail of an event, stored as JSON (camelCase) in <see cref="DepartureBaggageEvent.Data"/>.</summary>
public sealed record BaggageEventData
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public bool? AuthorityToLoad { get; init; }
    public bool? AuthorityToTransport { get; init; }
    public bool? BagTagStatus { get; init; }
    public string? PnrAddress { get; init; }
    public List<EventOnward> Onwards { get; init; } = [];
    public EventPassenger? Passenger { get; init; }
    public EventWeight? Weight { get; init; }
    /// <summary>The .I elements of the message, kept as inbound information of the departure or transfer bag (null when there were none).</summary>
    public List<EventInbound>? Inbounds { get; init; }
    /// <summary>BPM only: .J, .U, .B and .Q as parsed.</summary>
    public EventProcessing? Processing { get; init; }
    /// <summary>BPM only: what the message says about the bag of this event.</summary>
    public EventTag? Tag { get; init; }
}

public sealed record EventOnward(string AirlineCode, string FlightNumber, string FlightDate, string Destination, char? Class);

public sealed record EventPassenger(char? Status, string? Name, string? SequenceNumber, string? SecurityNumber, char? Class,
    char? ProfileStatus, string? SeatNumber);

public sealed record EventWeight(string? Indicator, string? CheckedBagCount, string? CheckedWeight, string? UncheckedWeight,
    string? Unit, string? Length, string? Width, string? Height, string? BaggageTypeCode);

public sealed record EventProcessing(
    EventProcessingInfo? Info,
    List<EventLoadUnit> LoadUnits,
    List<EventIrregularity> Irregularities,
    List<string> LoadSequenceNumbers);

public sealed record EventProcessingInfo(string SecondaryCode, string AgentId, string ScannerId, string Date, string Time,
    string ReadLocation, string SendLocation);

public sealed record EventLoadUnit(string StowageDeviceId, string Compartment, string BagType, char? Class, string Destination,
    string Sealed, string ConnectionAirline, string ConnectionFlight, string ConnectionDate, string ConnectionDestination);

public sealed record EventIrregularity(string StatusCode, string TagNumber, string ConsecutiveTags);

/// <summary>The BPM data of one bag: its .U, .Q, .B and .X.</summary>
public sealed record EventTag(string? LoadUnit, string? Compartment, string? LoadSequence, string? StatusCode, List<EventScreening> Screening);

public sealed record EventScreening(string? Instruction, string? Result, string? Reason, string? Method, string? Autograph, string? FreeText);

/// <summary>An .I element: the inbound flight of a bag and the airport it boarded at.</summary>
public sealed record EventInbound(string AirlineCode, string FlightNumber, string FlightDate, string Origin, char? Class);
