using Aero.Flight.Application.OpsFlights.Queries;

namespace Aero.Flight.Api.Endpoints.Resources;

// The Movements filter query string (same names as /api/flights), for the Gantt endpoints.
public sealed record FlightFilterParameters(
    string[]? Direction, string? AirlineCode, string? Search, string[]? TerminalCode, string[]? CountryType, string[]? Statuses, string[]? FlightType)
{
    public FlightFilter ToFilter() => new(Direction, AirlineCode, Search, TerminalCode, CountryType, Statuses, FlightType);
}
