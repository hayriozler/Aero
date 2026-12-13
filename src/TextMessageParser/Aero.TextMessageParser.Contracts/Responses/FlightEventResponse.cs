namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>One BCM about a flight: MessageType is FOM, FCM or DBM. Destination is the .F destination of this message; NextDestination, FinalDestination and Destinations are those of the flight (first seen first, empty when the event has no flight). The id is the id of the event, used for afterId and the consumed call.</summary>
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
    string? Destination,
    string? NextDestination,
    string? FinalDestination,
    IReadOnlyList<string> Destinations,
    DateTime CreatedAtUtc,
    DateOnly? FlightDay = null);
