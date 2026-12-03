namespace Aero.Scanner.Contracts.Requests.TextMessages;

public sealed record TextMessageBcmRequest(
    long Id,
    string SubType,
    char? AckRequest,
    char? SourceIndicator,
    string SourceAirport,
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate);
