namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AirlineResponse(
    string Code, string IataCode, string? IcaoCode,
    string? FlightNumberCode, string? Callsign, string? Name, string? DisplayName,
    string? ParentAirlineCode, string? CountryCode);
