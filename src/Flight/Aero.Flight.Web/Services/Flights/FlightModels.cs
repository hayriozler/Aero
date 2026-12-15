namespace Aero.Flight.Web.Services.Flights;

public sealed record MergedFlightRow(
    long? ArrivalId,
    long? DepartureId,
    string FlightCode,
    DateOnly FlightDate,
    string? ArrivalStatus,
    string? DepartureStatus,
    DateTimeOffset? Sta,
    DateTimeOffset? Eta,
    DateTimeOffset? Std,
    DateTimeOffset? Etd,
    string? Registration,
    string? OriginAirportCode,
    string? DestinationAirportCode,
    string? ArrivalGates,
    string? DepartureGates,
    string? ArrivalTerminalCode,
    string? DepartureTerminalCode,
    string? ArrivalAircraftTypeCode,
    string? DepartureAircraftTypeCode,
    string? ArrivalBaggageBelts,
    string? DepartureCounters);

public sealed record FlightsPageResult(
    IReadOnlyList<MergedFlightRow> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record GanttItem(
    long Id,
    long FlightId,
    string ResourceType,
    string ResourceCode,
    DateTimeOffset Start,
    DateTimeOffset End,
    string FlightDisplay,
    string Direction,
    string? State = null,
    string? Color = null,
    bool Billed = false);

public sealed record GanttColors(string Open, string Closed, string Other);

public sealed record UnassignedFlightItem(
    long FlightId,
    string Direction,
    string FlightCode,
    DateTimeOffset ScheduledTime);

public sealed record OpsOverview(
    int ArrivalsCount,
    int DeparturesCount,
    int UnallocatedGatesCount,
    IReadOnlyList<OpsMovementTime> MovementTimes,
    IReadOnlyList<OpsResourceOccupancy> ResourceOccupancy,
    IReadOnlyList<OpsUpcomingDeparture> NextOffBlocks,
    IReadOnlyList<OpsUpcomingArrival> NextOnBlocks);

public sealed record OpsMovementTime(DateTimeOffset ScheduledTime, string Direction);

public sealed record OpsResourceOccupancy(string ResourceType, int OccupiedCount);

public sealed record OpsUpcomingDeparture(
    long DepartureFlightId,
    string FlightCode,
    string DestinationAirportCode,
    string NextAirportCode,
    DateTimeOffset Std,
    DateTimeOffset? Etd,
    string? Gate,
    string Status);

public sealed record OpsUpcomingArrival(
    long ArrivalFlightId,
    string FlightCode,
    string OriginAirportCode,
    string PreviousAirportCode,
    DateTimeOffset Sta,
    DateTimeOffset? Eta,
    string? Gate,
    string Status);
