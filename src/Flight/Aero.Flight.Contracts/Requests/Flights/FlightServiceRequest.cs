namespace Aero.Flight.Contracts.Requests.Flights;

public sealed record FlightServiceRequest(
    string ServiceCode,
    DateTimeOffset? BeginPlan,
    DateTimeOffset? EndPlan,
    decimal? AmountPlan,
    DateTimeOffset? BeginActual,
    DateTimeOffset? EndActual,
    decimal? AmountActual,
    string? HandlingAgentCode,
    string? Comment,
    string? PayerCompanyCode = null);
