namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AircraftTypeResponse(
    string Code, string? IataCode, string? IataSubCode, string? IcaoCode, string? SizeCategory,
    string? NoiseCategory, string? Manufacturer, string? Model, decimal? Mtow,
    decimal? LandingWeight, int? AvgSeatCapacity, bool IsBridgeRequired);
