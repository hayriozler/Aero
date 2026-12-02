namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AircraftResponse(
    string Code, string AircraftTypeCode, string? AirlineCode, string? Owner,
    string? SizeCategory, string? NoiseCategory, decimal? BillWeight, int? SeatCapacity);
