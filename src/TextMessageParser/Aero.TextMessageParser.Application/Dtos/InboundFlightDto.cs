namespace Aero.TextMessageParser.Application.Dtos;

/// <summary>An .I element: the inbound flight of a bag and the airport it boarded at (<see cref="Origin"/>).</summary>
public sealed record InboundFlightDto(
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Origin,
    char? Class);
