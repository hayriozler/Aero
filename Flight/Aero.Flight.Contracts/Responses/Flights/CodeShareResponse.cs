namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record CodeShareResponse(
    long Id,
    long FlightId,
    string AirlineCode,
    string FlightNumber);
