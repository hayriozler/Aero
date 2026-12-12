namespace Aero.Scanner.Contracts.Dtos;

/// <summary>PointType, Stage753 and Direction are the names of the values.</summary>
public sealed record TrackingPointDto(
    int Id,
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

public sealed record TrackingPointAliasDto(int Id, int TrackingPointId, string Code);
