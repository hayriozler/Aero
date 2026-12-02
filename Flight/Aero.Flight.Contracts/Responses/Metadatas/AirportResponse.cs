namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AirportResponse(
    string Code, string? IataCode, string? IcaoCode,
    string? Name, string? DisplayName,
    string? CountryCode, string? TimezoneCode);
