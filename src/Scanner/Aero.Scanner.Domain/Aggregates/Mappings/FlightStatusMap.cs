namespace Aero.Scanner.Domain.Aggregates.Mappings;

/// <summary>
/// What a status code of the flight system means in the Scanner. Direction is "Arrival" or "Departure", because the two
/// have different statuses. TargetStatus is the name of an <c>ArrivalFlightStatus</c> or <c>DepartureFlightStatus</c> value.
/// </summary>
public sealed class FlightStatusMap
{
    public const string Arrival = "Arrival";
    public const string Departure = "Departure";

    public string Direction { get; private set; } = string.Empty;
    public string SourceStatus { get; private set; } = string.Empty;
    public string TargetStatus { get; private set; } = string.Empty;

    private FlightStatusMap() { }

    public static FlightStatusMap Create(string direction, string sourceStatus, string targetStatus) => new()
    {
        Direction = direction.Trim(),
        SourceStatus = sourceStatus.Trim().ToUpperInvariant(),
        TargetStatus = targetStatus.Trim(),
    };

    public void Update(string targetStatus) => TargetStatus = targetStatus.Trim();
}
