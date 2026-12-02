namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record AircraftRequest(
    string Code, string AircraftTypeCode, string? AirlineCode, string? Owner,
    string? SizeCategory, string? NoiseCategory,
    decimal? BillWeight, int? SeatCapacity);
