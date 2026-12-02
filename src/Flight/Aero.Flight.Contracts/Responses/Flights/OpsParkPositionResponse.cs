namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record OpsParkPositionResponse(
    long Id,
    long? ArrivalFlightId,
    long? DepartureFlightId,
    string? Code,
    string? LastCode,
    DateTimeOffset BeginPlan,
    DateTimeOffset EndPlan,
    DateTimeOffset? BeginActual,
    DateTimeOffset? EndActual,
    string? PayerCompanyCode);
