namespace Aero.Flight.Application.OpsFlights.Queries;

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
