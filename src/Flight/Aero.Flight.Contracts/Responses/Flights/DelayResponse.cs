namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record DelayResponse(
    long Id,
    long FlightId,
    string DelayCode,
    decimal? DelayMinutes,
    string? Comment);
