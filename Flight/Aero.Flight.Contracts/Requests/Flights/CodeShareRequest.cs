namespace Aero.Flight.Contracts.Requests.Flights;

public sealed record CodeShareRequest(
    string AirlineCode,
    string FlightNumber);
