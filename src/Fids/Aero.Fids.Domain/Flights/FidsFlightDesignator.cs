namespace Aero.Fids.Domain.Flights;

// The first designator of a flight is the operating one, the rest are its code shares.
public sealed record FidsFlightDesignator(string AirlineCode, string FlightNumber, string? AirlineName = null);
