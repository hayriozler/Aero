namespace Aero.TextMessageParser.Contracts.Responses;

public sealed record ParsedMessageResponse(
    long Id,
    long TextMessageId,
    string MessageType,
    char? AckRequest,
    char? SourceIndicator,
    string SourceAirport,
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string? Destination,
    bool? AuthorityToLoad,
    bool? AuthorityToTransport,
    bool? BagTagStatus,
    List<string> BagTags,
    List<ParsedOnwardFlightResponse> Onwards,
    ParsedPassengerResponse? Passenger,
    ParsedBaggageWeightResponse? Weight,
    DateTime CreatedAtUtc,
    List<ParsedInboundFlightResponse>? Inbounds = null,
    DateOnly? FlightDay = null);
