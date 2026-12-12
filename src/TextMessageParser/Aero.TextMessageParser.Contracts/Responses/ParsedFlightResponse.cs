namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>
/// The current baggage state of a flight at an airport, from its BCM FOM and FCM messages. A flight can have several destinations
/// (multi-sector or multi-leg): <see cref="Destinations"/> lists them in the order first seen and is the source of truth;
/// <see cref="NextDestination"/> is the first of them (the next sector) and <see cref="FinalDestination"/> the last (the end of the
/// routing); both are null when no message named a destination and equal for a single-destination flight.
/// </summary>
public sealed record ParsedFlightResponse(
    long Id,
    string AirlineCode,
    string FlightNumber,
    string FlightDate,
    string Airport,
    string? NextDestination,
    string? FinalDestination,
    IReadOnlyList<string> Destinations,
    string State,
    DateTime StateChangedAtUtc,
    DateTime? OpenedAtUtc,
    DateTime? ClosedAtUtc,
    long LastTextMessageId,
    DateTime UpdatedAtUtc,
    DateOnly? FlightDay = null);
