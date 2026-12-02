namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record OpsRoutingResponse(
    long Id,
    long FlightId,
    string AirportCode,
    int LegNumber);
