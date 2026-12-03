namespace Aero.Flight.Contracts.Requests.Flights;

public sealed record FlightResourceRequest(
    string? Code,
    DateTimeOffset? BeginPlan,
    DateTimeOffset? EndPlan,
    string? StatusCode,
    DateTimeOffset? BeginActual = null,
    DateTimeOffset? EndActual = null,
    string? PayerCompanyCode = null,
    bool IsComplimentary = false,
    string? CheckinClassCode = null);
