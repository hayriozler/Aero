namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>An .I element: the inbound flight of a bag and the airport it boarded at (<see cref="Origin"/>).</summary>
public sealed record ParsedInboundFlightResponse(
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string Origin,
    char? Class);
