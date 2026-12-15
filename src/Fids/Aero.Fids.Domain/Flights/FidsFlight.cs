namespace Aero.Fids.Domain.Flights;

public sealed record FidsFlight(
    long FlightId,
    string FlightType,
    IReadOnlyList<FidsFlightDesignator> Designators,
    DateOnly FlightDate,
    string Status,
    DateTimeOffset ScheduledTime,
    string ScheduledTimeLocal,
    DateTimeOffset? EstimatedTime,
    string? EstimatedTimeLocal,
    string? TerminalCode,
    string RouteAirportCode,
    IReadOnlyList<FidsResource> Resources,
    string? RouteAirportName = null,
    string? RouteCountryName = null,
    string? AirlineName = null,
    string? RouteViaAirportCode = null,
    IReadOnlyList<FidsRouteAirport>? RouteAirports = null)
{
    /// <summary>
    /// The airport codes of the route in the order the flight passes them, without repeats: an arrival is
    /// origin then previous airport, a departure next airport then final destination. A direct flight has one.
    /// </summary>
    public IReadOnlyList<string> RouteCodes()
    {
        var end = RouteAirportCode.Trim();
        var via = RouteViaAirportCode?.Trim();
        if (string.IsNullOrEmpty(via) || string.Equals(via, end, StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrEmpty(end) ? [] : [end];
        if (string.IsNullOrEmpty(end))
            return [via];

        return string.Equals(FlightType, "Arrival", StringComparison.OrdinalIgnoreCase) ? [end, via] : [via, end];
    }
}

/// <summary>One airport of a route as screens show it: code, name and the country's name.</summary>
public sealed record FidsRouteAirport(string Code, string? Name, string? CountryName);
