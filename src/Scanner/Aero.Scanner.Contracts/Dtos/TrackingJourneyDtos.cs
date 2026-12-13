namespace Aero.Scanner.Contracts.Dtos;

/// <summary>
/// What is known to have happened to the bags of one tag number between two dates. No passenger data. From and To are the dates
/// applied to the flight date of an event, else the day it happened (UTC); null: no limit.
/// </summary>
public sealed record BagJourneyDto(
    string TagNumber,
    DateOnly? From,
    DateOnly? To,
    BagJourneySummaryDto Summary,
    IReadOnlyList<BagJourneyEventDto> Events);

/// <summary>The first evidence of each Resolution 753 tracking point, null where there is none.</summary>
public sealed record BagJourneySummaryDto(
    BagJourneyEvidenceDto? Acceptance,
    BagJourneyEvidenceDto? Load,
    BagJourneyEvidenceDto? Transfer,
    BagJourneyEvidenceDto? Arrival);

/// <summary>Basis "Tracking": an event of that point. "Message": acceptance taken from the BSM of a locally checked-in bag.</summary>
public sealed record BagJourneyEvidenceDto(
    Guid EventUid,
    string EventType,
    DateTime OccurredAtUtc,
    string TimeQuality,
    string Source,
    string Basis,
    string? TrackingPointCode);

/// <summary>
/// One event. EventType is as recorded. EffectiveEventType is with the location codes as they are mapped now: it differs when
/// the read location of a BPM got its tracking point after the event was recorded.
/// </summary>
public sealed record BagJourneyEventDto(
    Guid EventUid,
    DateTime OccurredAtUtc,
    DateTime RecordedAtUtc,
    string TimeQuality,
    string Source,
    string Origin,
    string EventType,
    string EffectiveEventType,
    string Direction,
    string? AirlineCode,
    string? FlightNumber,
    DateOnly? FlightDate,
    string StationCode,
    string? HandlingCompanyCode,
    string? ResultCode,
    string? ReasonCode,
    string? RawLocation,
    BagJourneyPointDto? TrackingPoint,
    string? ContainerCode,
    string? Compartment,
    string? LoadSequence,
    int? HandheldTerminalId,
    string? UserName);

public sealed record BagJourneyPointDto(int Id, string Code, string Name, string PointType, string Stage753);

/// <summary>A location code that events carry and no tracking point alias explains.</summary>
public sealed record UnmappedLocationDto(string Location, int Events, DateTime FirstSeenUtc, DateTime LastSeenUtc);
