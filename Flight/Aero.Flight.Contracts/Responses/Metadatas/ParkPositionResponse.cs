namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record ParkPositionResponse(
    string Code, string? TypeCode,
    string? Description, int? Capacity,
    decimal? Latitude, decimal? Longitude, decimal? Angle);
