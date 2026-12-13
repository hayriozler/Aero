namespace Aero.Scanner.Contracts.Requests;

/// <summary>Without an airport code the point is at the tenant's home airport.</summary>
public sealed record CreateTrackingPointRequest(
    string? AirportCode,
    string? TerminalCode,
    string Code,
    string Name,
    string PointType,
    string Stage753,
    string Direction,
    bool RequiresContainer = false,
    bool CountsAsAircraftLoad = false);

public sealed record UpdateTrackingPointRequest(
    string AirportCode,
    string? TerminalCode,
    string Code,
    string Name,
    string PointType,
    string Stage753,
    string Direction,
    bool RequiresContainer,
    bool CountsAsAircraftLoad,
    bool IsActive);

public sealed record CreateTrackingPointAliasRequest(string Code);
