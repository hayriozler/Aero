namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>One BCM about a flight: MessageType is FOM, FCM or DBM. The id is the id of the event, used for afterId and the consumed call.</summary>
public sealed record FlightEventResponse(
    long Id,
    long TextMessageId,
    string MessageType,
    DateTime EventTimeUtc,
    char? AckRequest,
    char? SourceIndicator,
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string Airport,
    DateTime CreatedAtUtc);
