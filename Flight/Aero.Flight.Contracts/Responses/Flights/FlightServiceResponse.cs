namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record FlightServiceResponse(
    long Id,
    long FlightId,
    string ServiceCode,
    DateTimeOffset? BeginPlan,
    DateTimeOffset? EndPlan,
    decimal? AmountPlan,
    DateTimeOffset? BeginActual,
    DateTimeOffset? EndActual,
    decimal? AmountActual,
    string? HandlingAgentCode,
    string? Comment,
    string? PayerCompanyCode);
