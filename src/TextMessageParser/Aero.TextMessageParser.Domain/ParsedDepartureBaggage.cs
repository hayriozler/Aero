namespace Aero.TextMessageParser.Domain;

public static class BaggageStatus
{
    public const string Active = "ACTIVE";
    public const string Deleted = "DELETED";
    public const string Unloaded = "UNLOADED";
}

/// <summary>
/// The current state of one bag on one flight, built from every BSM, BSM CHG, BSM DEL, BPM and BUM that mentioned it.
/// One row per tag number + flight + date (unique index). What happened, message by message, is in <see cref="DepartureBaggageEvent"/>.
/// </summary>
public sealed class ParsedDepartureBaggage
{
    private ParsedDepartureBaggage() { }

    public long Id { get; private set; }
    public string TagNumber { get; private set; } = null!;
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    public string? Destination { get; private set; }
    public char? SourceIndicator { get; private set; }
    public string? SourceAirport { get; private set; }
    public bool? AuthorityToLoad { get; private set; }
    public bool? AuthorityToTransport { get; private set; }
    public bool? BagTagStatus { get; private set; }
    public string? WeightIndicator { get; private set; }
    public string? CheckedBagCount { get; private set; }
    public string? CheckedWeight { get; private set; }
    public string? UncheckedWeight { get; private set; }
    public string? WeightUnit { get; private set; }
    public string? BagLength { get; private set; }
    public string? BagWidth { get; private set; }
    public string? BagHeight { get; private set; }
    public string? BaggageTypeCode { get; private set; }

    /// <summary>ACTIVE, DELETED (BSM DEL) or UNLOADED (BUM), see <see cref="BaggageStatus"/>.</summary>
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

    public List<ParsedDepartureBaggageOnward> Onwards { get; private set; } = [];

    public static ParsedDepartureBaggage Create(string tagNumber, string airlineCode, string flightNumber, string flightDate,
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

    /// <summary>
    /// True when a message with this key may change the bag: it is not older than the last message applied. Compared by
    /// message time, then part number, then text message id. An older BSM can therefore not overwrite a newer BSM CHG.
    /// </summary>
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

    /// <summary>Applies the flight and source values a BSM, BSM CHG or BPM carries. A value the message does not carry keeps its current value.</summary>
    public void ApplyDeparture(string airlineCode, string flightNumber, string flightDate, DateOnly? flightDay, string? destination,
        char? sourceIndicator, string? sourceAirport)
    {
        if (!string.IsNullOrEmpty(airlineCode)) AirlineCode = airlineCode;
        if (!string.IsNullOrEmpty(flightNumber)) FlightNumber = flightNumber;
        if (!string.IsNullOrEmpty(flightDate))
        {
            FlightDate = flightDate;
            FlightDay = flightDay;
        }
        ApplySource(destination, sourceIndicator, sourceAirport);
    }

    /// <summary>The authorities of .S, stated by a BSM or BSM CHG.</summary>
    public void ApplyAuthority(bool authorityToLoad, bool authorityToTransport, bool bagTagStatus)
    {
        AuthorityToLoad = authorityToLoad;
        AuthorityToTransport = authorityToTransport;
        BagTagStatus = bagTagStatus;
    }

    public void ApplySource(string? destination, char? sourceIndicator, string? sourceAirport)
    {
        if (!string.IsNullOrEmpty(destination)) Destination = destination;
        if (sourceIndicator is not null) SourceIndicator = sourceIndicator;
        if (!string.IsNullOrEmpty(sourceAirport)) SourceAirport = sourceAirport;
    }

    public void ApplyWeight(string indicator, string checkedBagCount, string checkedWeight, string uncheckedWeight,
        string unit, string length, string width, string height, string baggageTypeCode)
    {
        WeightIndicator = NullIfEmpty(indicator);
        CheckedBagCount = NullIfEmpty(checkedBagCount);
        CheckedWeight = NullIfEmpty(checkedWeight);
        UncheckedWeight = NullIfEmpty(uncheckedWeight);
        WeightUnit = NullIfEmpty(unit);
        BagLength = NullIfEmpty(length);
        BagWidth = NullIfEmpty(width);
        BagHeight = NullIfEmpty(height);
        BaggageTypeCode = NullIfEmpty(baggageTypeCode);
    }

    public void ReplaceOnwards(IEnumerable<ParsedDepartureBaggageOnward> onwards)
    {
        Onwards.Clear();
        Onwards.AddRange(onwards);
    }

    public void SetProcessingData(string? json) => ProcessingData = json;

    public void LinkPassenger(ParsedPassenger passenger) => Passenger = passenger;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

public sealed class ParsedDepartureBaggageOnward
{
    private ParsedDepartureBaggageOnward() { }
    public long Id { get; private set; }
    public long ParsedDepartureBaggageId { get; private set; }
    public string AirlineCode { get; private set; } = null!;
    public string FlightNumber { get; private set; } = null!;
    public string FlightDate { get; private set; } = null!;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    public string Destination { get; private set; } = null!;
    public char? Class { get; private set; }

    public static ParsedDepartureBaggageOnward Create(string airlineCode, string flightNumber, string flightDate, DateOnly? flightDay,
        string destination, char? flightClass) =>
        new() { AirlineCode = airlineCode, FlightNumber = flightNumber, FlightDate = flightDate, FlightDay = flightDay, Destination = destination, Class = flightClass };
}
