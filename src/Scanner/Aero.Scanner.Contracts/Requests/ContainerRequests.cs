namespace Aero.Scanner.Contracts.Requests;

public sealed record CreateContainerRequest(
    int FlightId,
    string ContainerCode,
    string ContainerTypeCode,
    string ContainerStatusCode,
    string ContainerClassCode,
    string ContainerDestination);

public sealed record UpdateContainerRequest(
    string ContainerCode,
    string ContainerTypeCode,
    string ContainerStatusCode,
    string ContainerClassCode,
    string ContainerDestination);

public sealed record CreateContainerTypeRequest(
    string Code,
    string Description,
    bool IsAllDestination,
    bool IsTransfer);

public sealed record UpdateContainerTypeRequest(
    string Description,
    bool IsAllDestination,
    bool IsTransfer);

public sealed record CreateContainerStatusRequest(
    string Code,
    string Description);

public sealed record UpdateContainerStatusRequest(
    string Description);

public sealed record CreateContainerClassRequest(
    string ContainerTypeCode,
    string ClassCode,
    string Description);

public sealed record UpdateContainerClassRequest(
    string Description);

public sealed record CreateAirlineClassMapRequest(
    string AirlineCode,
    char SourceClass,
    char TargetClass);

public sealed record UpdateAirlineClassMapRequest(
    char TargetClass);

public sealed record CreateFlightStatusMapRequest(
    string Direction,
    string SourceStatus,
    string TargetStatus);

public sealed record UpdateFlightStatusMapRequest(
    string TargetStatus);

public sealed record CreateResourceStatusMapRequest(
    string SourceResourceName,
    string SourceResourceStatus,
    string TargetResourceStatus);

public sealed record UpdateResourceStatusMapRequest(
    string TargetResourceStatus);

/// <summary>A flight pushed by an AODB (the flight interface). Direction is "Arrival" or "Departure".</summary>
public sealed record FlightInterfaceFlight(
    string Direction,
    string RemoteId,
    string AirlineCode,
    string FlightNumber,
    DateTimeOffset Scheduled,
    DateTimeOffset? Estimated,
    string? OtherAirport,
    string? Status,
    string? Terminal,
    string? Registration,
    string? ParkingPosition,
    string? Belts,
    string? CountryType = null,
    string? StopAirport = null);

public sealed record CreateArrivalDayOffsetRequest(
    string AirlineCode,
    string FlightNumber,
    int DaysAfterDeparture);

public sealed record UpdateArrivalDayOffsetRequest(
    int DaysAfterDeparture);
