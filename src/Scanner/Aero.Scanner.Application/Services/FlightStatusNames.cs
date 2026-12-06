using Aero.Scanner.Domain.Enums;

namespace Aero.Scanner.Application;

/// <summary>The Scanner flight statuses a flight system's status code can be mapped to.</summary>
public static class FlightStatusNames
{
    public static IReadOnlyList<string> For(string direction) => direction switch
    {
        "Arrival" => [.. Enum.GetNames<ArrivalFlightStatus>()],
        "Departure" => [.. Enum.GetNames<DepartureFlightStatus>()],
        _ => [],
    };

    public static bool IsValid(string direction, string? status) =>
        status is not null && For(direction).Contains(status, StringComparer.Ordinal);
}
