namespace Aero.Flight.Contracts.Requests.Flights;

public sealed record DelayRequest(
    string DelayCode,
    decimal? DelayMinutes,
    string? Comment);
