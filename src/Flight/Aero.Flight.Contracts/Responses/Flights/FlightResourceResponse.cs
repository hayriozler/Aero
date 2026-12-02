namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record FlightResourceResponse(
    long Id,
    long FlightId,
    string? Code,
    string? LastCode,
    DateTimeOffset? BeginPlan,
    DateTimeOffset? EndPlan,
    DateTimeOffset? BeginActual,
    DateTimeOffset? EndActual,
    string? StatusCode,
    string? PayerCompanyCode,
    bool IsComplimentary,
    string? CheckinClassCode = null);


