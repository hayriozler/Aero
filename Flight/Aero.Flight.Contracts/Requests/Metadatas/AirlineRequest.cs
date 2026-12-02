namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record AirlineRequest(
    string Code, string IataCode, string? IcaoCode,
    string? Callsign, string? Name, string? DisplayName,
    string? ParentAirlineCode, string? CountryCode);
