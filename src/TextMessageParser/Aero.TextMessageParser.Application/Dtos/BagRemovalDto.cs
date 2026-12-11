namespace Aero.TextMessageParser.Application.Dtos;

public sealed record BagRemovalDto(
    long Id,
    char? AckRequest,
    char SourceIndicator,
    string SourceAirportCode,
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Destination,
    List<string> BagTags,
    string? PartNumber = null,
    List<OnwardFlightDto>? Onwards = null,
    List<InboundFlightDto>? Inbounds = null);
