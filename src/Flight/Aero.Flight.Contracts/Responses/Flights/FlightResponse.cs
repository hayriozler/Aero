namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record FlightResponse(long Id, string Direction, string AirlineCode, string FlightNumber,
    DateTimeOffset Scheduled, string Status);
