namespace Aero.Flight.Contracts.Requests.Flights;

public sealed record OpsParkPositionRequest(
    string? Code,
    DateTimeOffset BeginPlan,
    DateTimeOffset EndPlan,
    DateTimeOffset? BeginActual = null,
    DateTimeOffset? EndActual = null,
    string? PayerCompanyCode = null);
