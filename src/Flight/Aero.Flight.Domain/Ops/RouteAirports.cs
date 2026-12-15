namespace Aero.Flight.Domain.Ops;

// Both route airports of a flight are always set: when one is missing it takes the other. Every entity goes through here.
public static class RouteAirports
{
    public static (string First, string Second) Fill(string? first, string? second, string firstName, string secondName)
    {
        first = string.IsNullOrWhiteSpace(first) ? null : first.Trim();
        second = string.IsNullOrWhiteSpace(second) ? null : second.Trim();
        if (first is null && second is null)
            throw new MissingRouteAirportException($"A flight needs its {firstName} or its {secondName}; both are missing.");

        return (first ?? second!, second ?? first!);
    }
}

public sealed class MissingRouteAirportException(string message) : InvalidOperationException(message);
