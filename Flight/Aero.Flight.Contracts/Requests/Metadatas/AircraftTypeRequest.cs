namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record AircraftTypeRequest(
    string Code, string IataCode, string? IataSubCode, string? IcaoCode, string? SizeCategory,
    string? NoiseCategory, string? Manufacturer, string? Model, decimal? Mtow,
    decimal? LandingWeight, int? AvgSeatCapacity, bool IsBridgeRequired);
