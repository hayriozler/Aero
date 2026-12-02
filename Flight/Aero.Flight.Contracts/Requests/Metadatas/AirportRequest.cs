namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record AirportRequest(
    string Code, string? IataCode, string? IcaoCode,
    string? Name, string? DisplayName, string? CountryCode, string? TimezoneCode);
