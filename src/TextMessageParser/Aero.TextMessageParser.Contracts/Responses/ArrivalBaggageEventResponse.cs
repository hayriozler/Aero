namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>
/// What one message said about one inbound-only (terminating) bag. MessageType is BSM, BSMCHG, BSMDEL or BPM. The inbound flight
/// (<see cref="AirlineCode"/>, <see cref="FlightNumber"/>, <see cref="FlightDate"/>, <see cref="Origin"/>, <see cref="InboundClass"/>) is the
/// last .I element of the message; <see cref="Inbounds"/> lists all of them in order. <see cref="ArrivalAirport"/> is the .V airport. The id is
/// the id of the event, used for afterId and the consumed call.
/// </summary>
public sealed record ArrivalBaggageEventResponse(
    long Id,
    long TextMessageId,
    string MessageType,
    DateTime EventTimeUtc,
    char? AckRequest,
    char? SourceIndicator,
    string ArrivalAirport,
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string? Origin,
    char? InboundClass,
    string TagNumber,
    string? PnrAddress,
    IReadOnlyList<ParsedInboundFlightResponse> Inbounds,
    ParsedPassengerResponse? Passenger,
    ParsedBaggageWeightResponse? Weight,
    DateTime CreatedAtUtc,
    DateOnly? FlightDay = null,
    bool Applied = true,
    ParsedProcessingResponse? Processing = null);
