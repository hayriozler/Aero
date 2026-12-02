namespace Aero.TextMessageParser.Contracts.Responses;

public sealed record ParsedOnwardFlightResponse(
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string Destination,
    char? Class);
