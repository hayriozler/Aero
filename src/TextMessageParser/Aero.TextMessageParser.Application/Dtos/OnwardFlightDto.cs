namespace Aero.TextMessageParser.Application.Dtos;

public sealed record OnwardFlightDto(
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Destination,
    char? Class);
