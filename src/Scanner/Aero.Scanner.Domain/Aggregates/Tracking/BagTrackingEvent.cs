using System.Globalization;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Tracking;

/// <summary>
/// One thing that happened to a bag. Insert only: a wrong event is followed by a <see cref="TrackingEventType.Voided"/> one that
/// points at it. The flight, airline and handling company are kept as they were at the time. Bags and flights are referred to by
/// id without a foreign key, so removing them leaves the history. No passenger data.
/// </summary>
public sealed class BagTrackingEvent : Entity<long>
{
    public Guid EventUid { get; init; } = Guid.CreateVersion7();
    public required TrackingSource Source { get; init; }
    /// <summary>Unique within <see cref="Source"/>: the same fact reported again has the same key.</summary>
    public required string SourceKey { get; init; }
    public required EventOrigin Origin { get; init; }
    public required string TagNumber { get; init; }
    public required TrackingDirection Direction { get; init; }
    public long? DepartureBagId { get; init; }
    public long? ArrivalBagId { get; init; }
    public int? DepartureFlightId { get; init; }
    public int? ArrivalFlightId { get; init; }
    public string? AirlineCode { get; init; }
    public string? FlightNumber { get; init; }
    public DateOnly? FlightDate { get; init; }
    public string? HandlingCompanyCode { get; init; }
    public required string StationCode { get; init; }
    public required TrackingEventType EventType { get; init; }
    public string? ResultCode { get; init; }
    public string? ReasonCode { get; init; }
    public int? TrackingPointId { get; init; }
    /// <summary>The location as sent, kept so that an alias added later still places the event.</summary>
    public string? RawLocation { get; init; }
    public required DateTime OccurredAtUtc { get; init; }
    public required DateTime RecordedAtUtc { get; init; }
    public required TimeQuality TimeQuality { get; init; }
    public int? HandheldTerminalId { get; init; }
    public string? UserName { get; init; }
    public long? TextMessageId { get; init; }
    public string? ContainerCode { get; init; }
    public string? Compartment { get; init; }
    public string? LoadSequence { get; init; }
    public long? CorrectsEventId { get; init; }

    /// <summary>The result of a load that was forced.</summary>
    public const string ForcedResult = "Forced";

    /// <summary>
    /// The source key of an event a text message caused. The history copy writes the same form, so applying a message again does
    /// not add a second event. The flight is part of it because one message can say the same about a tag on two flights (an arrival
    /// bag moved to its configured day); it, not the bag, because an event can be recorded before its bag is known.
    /// </summary>
    public static string MessageSourceKey(long textMessageId, string tagNumber, TrackingEventType eventType,
        TrackingDirection direction, int? flightId)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{textMessageId}:{tagNumber}:{eventType}");
        return flightId is { } flight
            ? string.Create(CultureInfo.InvariantCulture, $"{key}:{(direction == TrackingDirection.Departure ? 'D' : 'A')}{flight}")
            : key;
    }
}
