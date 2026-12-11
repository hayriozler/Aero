namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>The current baggage state of a flight at an airport, from its BCM FOM and FCM messages.</summary>
public sealed record ParsedFlightResponse(
    long Id,
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string Airport,
    string State,
    DateTime StateChangedAtUtc,
    DateTime? OpenedAtUtc,
    DateTime? ClosedAtUtc,
    long LastTextMessageId,
    DateTime UpdatedAtUtc);
