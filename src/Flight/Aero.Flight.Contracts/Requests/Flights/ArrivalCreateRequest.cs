namespace Aero.Flight.Contracts.Requests.Flights;

public sealed record ArrivalCreateRequest(
    string AirlineCode,
    string FlightNumber,
    DateTimeOffset Sta,
    string OriginAirportCode,
    string? FlightTypeCode = null,
    string? CallSign = null,
    string? OperatingAirlineCode = null,
    string? AircraftCode = null,
    string? AircraftTypeCode = null,
    string? TerminalCode = null,
    string? HandlingAgentCode = null,
    string? Comment = null,
    int? PaxTotal = null,
    int? CodeshareNumber = null,
    string? PreviousAirportCode = null);
