using System.Text.Json;

namespace Aero.TextMessageParser.Domain;

/// <summary>
/// The current state of one inbound (terminating) bag on its inbound flight, built from the BSM, BSM CHG, BSM DEL and BPM messages that
/// named it with an .I element and no .F and no .O (see the routing rule in <c>BagMessageRouting</c>). One row per tag number + inbound
/// flight + date (unique index). What happened, message by message, is in <see cref="ArrivalBaggageEvent"/>. A bag of the departure or
/// transfer side is a <see cref="ParsedDepartureBaggage"/>; the two never share a row.
/// </summary>
public sealed class ParsedArrivalBaggage
{
    private ParsedArrivalBaggage() { }

    public long Id { get; private set; }
    public string TagNumber { get; private set; } = null!;
    /// <summary>The inbound flight (.I), kept inline: airline, number and date. There is no arrival flight table, a BCM (FOM, FCM) is about departures only.</summary>
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    /// <summary>The boarding airport of the inbound flight (.I).</summary>
    public string? OriginAirport { get; private set; }
    /// <summary>The travel class of the .I element (the class on the inbound flight), when it had one.</summary>
    public char? InboundClass { get; private set; }
    /// <summary>The airport the bag arrives at: the .V airport.</summary>
    public string? ArrivalAirport { get; private set; }
    public char? SourceIndicator { get; private set; }
    public string? WeightIndicator { get; private set; }
    public string? CheckedBagCount { get; private set; }
    public string? CheckedWeight { get; private set; }
    public string? UncheckedWeight { get; private set; }
    public string? WeightUnit { get; private set; }

    /// <summary>ACTIVE or DELETED (BSM DEL), see <see cref="BaggageStatus"/>. A bag is never UNLOADED on the arrival side (BUM needs .F).</summary>
    public string Status { get; private set; } = BaggageStatus.Active;
    public DateTime StatusChangedAtUtc { get; private set; }

    /// <summary>The latest BPM processing data (.J, .U, .B, .Q) as JSON; the full history is in the events.</summary>
    public string? ProcessingData { get; private set; }


    public long? PassengerId { get; private set; }
    public ParsedPassenger? Passenger { get; private set; }

    public long LastTextMessageId { get; private set; }
    /// <summary>Message time and .V part number of the last message applied: the order key, see <see cref="IsNewerOrSame"/>.</summary>
    public DateTime LastMessageAtUtc { get; private set; }
    public int LastPartNumber { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public static ParsedArrivalBaggage Create(string tagNumber, string airlineCode, string flightNumber, string flightDate,
        DateOnly? flightDay, long textMessageId, DateTime messageAtUtc, int partNumber) =>
        new()
        {
            TagNumber = tagNumber,
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            FlightDay = flightDay,
            LastTextMessageId = textMessageId,
            LastMessageAtUtc = messageAtUtc,
            LastPartNumber = partNumber,
            StatusChangedAtUtc = messageAtUtc,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

    /// <summary>True when a message with this key may change the bag: it is not older than the last one applied (time, part, id).</summary>
    public bool IsNewerOrSame(DateTime messageAtUtc, int partNumber, long textMessageId) =>
        (messageAtUtc, partNumber, textMessageId).CompareTo((LastMessageAtUtc, LastPartNumber, LastTextMessageId)) >= 0;

    public void Stamp(DateTime messageAtUtc, int partNumber, long textMessageId)
    {
        LastMessageAtUtc = messageAtUtc;
        LastPartNumber = partNumber;
        LastTextMessageId = textMessageId;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void SetStatus(string status, DateTime atUtc)
    {
        if (Status != status)
            StatusChangedAtUtc = atUtc;
        Status = status;
    }

    /// <summary>Applies what a message carries; a value it does not carry keeps its current value.</summary>
    public void ApplyArrival(string? originAirport, char? inboundClass, string? arrivalAirport, char? sourceIndicator)
    {
        if (!string.IsNullOrEmpty(originAirport)) OriginAirport = originAirport;
        if (inboundClass is not null) InboundClass = inboundClass;
        if (!string.IsNullOrEmpty(arrivalAirport)) ArrivalAirport = arrivalAirport;
        if (sourceIndicator is not null) SourceIndicator = sourceIndicator;
    }

    public void ApplyWeight(string? indicator, string? checkedBagCount, string? checkedWeight, string? uncheckedWeight, string? unit)
    {
        WeightIndicator = NullIfEmpty(indicator);
        CheckedBagCount = NullIfEmpty(checkedBagCount);
        CheckedWeight = NullIfEmpty(checkedWeight);
        UncheckedWeight = NullIfEmpty(uncheckedWeight);
        WeightUnit = NullIfEmpty(unit);
    }

    public void SetProcessingData(string? json) => ProcessingData = json;
    public void LinkPassenger(ParsedPassenger passenger) => Passenger = passenger;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

/// <summary>What one message said about one inbound bag. The same shape as <see cref="DepartureBaggageEvent"/>, in the arrival side's own table.</summary>
public sealed class ArrivalBaggageEvent
{
    private ArrivalBaggageEvent() { }

    public long Id { get; private set; }
    public long? ParsedArrivalBaggageId { get; private set; }
    public ParsedArrivalBaggage? Baggage { get; private set; }
    public string TagNumber { get; private set; } = null!;
    /// <summary>BSM, BSMCHG, BSMDEL or BPM.</summary>
    public string MessageType { get; private set; } = null!;
    public long TextMessageId { get; private set; }
    public DateTime EventTimeUtc { get; private set; }
    public int PartNumber { get; private set; }
    /// <summary>False when a newer message had already been applied to the bag: the event is history only.</summary>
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

    public static ArrivalBaggageEvent Create(long textMessageId, string messageType, string tagNumber, ParsedArrivalBaggage? baggage,
        DateTime eventTimeUtc, int partNumber, bool applied, char? ackRequest, char? sourceIndicator, string sourceAirport,
        string airlineCode, string flightNumber, string flightDate, DateOnly? flightDay, string? origin, ArrivalBaggageEventData data) =>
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

