namespace Aero.Flight.Application.OpsFlights.Queries;

public sealed record MergedFlightRow(
    long? ArrivalId,
    long? DepartureId,
    string FlightCode,
    string? ArrivalAirlineCode,
    string? ArrivalFlightNumber,
    string? DepartureAirlineCode,
    string? DepartureFlightNumber,
    DateOnly FlightDate,
    string? ArrivalStatus,
    string? DepartureStatus,
    DateTimeOffset? Sta,
    DateTimeOffset? Eta,
    DateTimeOffset? Std,
    DateTimeOffset? Etd,
    string? Registration,
    string? OriginAirportCode,
    string? DestinationAirportCode,
    string? ArrivalGates,
    string? DepartureGates,
    string? ArrivalTerminalCode,
    string? DepartureTerminalCode,
    string? ArrivalAircraftTypeCode,
    string? DepartureAircraftTypeCode,
    string? ArrivalBaggageBelts,
    string? DepartureCounters,
    string? ArrivalParkPositions,
    string? DepartureParkPositions,
    string? DepartureBaggageBelts = null,
    string? ArrivalCountryType = null,
    string? DepartureCountryType = null,
    // The airline codes above are Aero Flight's own keys (often the ICAO code); these are the IATA codes, which baggage
    // messages and handling contracts use.
    string? ArrivalAirlineIataCode = null,
    string? DepartureAirlineIataCode = null,
    // The last stop before this airport and the next one after it; the origin / destination itself for a direct flight.
    string? PreviousAirportCode = null,
    string? NextAirportCode = null,
    // The other designators the movement is sold under, in the order they were added.
    IReadOnlyList<FlightCodeShare>? ArrivalCodeShares = null,
    IReadOnlyList<FlightCodeShare>? DepartureCodeShares = null);

public sealed record FlightCodeShare(string AirlineCode, string FlightNumber);
