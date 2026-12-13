using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Mappings;

/// <summary>
/// How many days after its departure date (local, at the origin) an arriving flight lands (local, at this station). The flight number is
/// kept in the form of <see cref="FlightNumbers.Canonical"/>. Without a row the arrival is matched on the nearest date.
/// </summary>
public sealed class ArrivalDayOffset : CompositeEntity
{
    // A day earlier (date line) up to two days later (long flights): the dates an arrival is looked for in.
    public const int MinDays = -1;
    public const int MaxDays = 2;

    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public int DaysAfterDeparture { get; private set; }

    private ArrivalDayOffset() { }

    public static ArrivalDayOffset Create(string airlineCode, string flightNumber, int daysAfterDeparture) => new()
    {
        AirlineCode = airlineCode.Trim().ToUpperInvariant(),
        FlightNumber = FlightNumbers.Canonical(airlineCode, flightNumber),
        DaysAfterDeparture = daysAfterDeparture
    };

    public void Update(int daysAfterDeparture) => DaysAfterDeparture = daysAfterDeparture;
}
