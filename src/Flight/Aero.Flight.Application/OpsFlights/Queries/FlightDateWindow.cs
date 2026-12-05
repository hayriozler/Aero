namespace Aero.Flight.Application.OpsFlights.Queries;

// The flight list pairs arrivals with departures in memory, so it always reads a bounded range of days.
public static class FlightDateWindow
{
    public const string DefaultDaysConfigName = "Flights.DefaultRangeDays";
    public const int FallbackDefaultDays = 1;
    public const string MaxDaysConfigName = "Flights.MaxRangeDays";
    public const int FallbackMaxDays = 31;

    // A missing bound is defaultDays from the other (from today without either); a range is at most maxDays long.
    public static (DateOnly From, DateOnly To) Resolve(DateOnly? from, DateOnly? to, DateOnly today, int defaultDays, int maxDays)
    {
        maxDays = Math.Max(1, maxDays);
        defaultDays = Math.Clamp(defaultDays, 0, maxDays);
        var start = from ?? to?.AddDays(-defaultDays) ?? today;
        var end = to ?? start.AddDays(defaultDays);
        if (end.DayNumber - start.DayNumber > maxDays)
            end = start.AddDays(maxDays);
        return (start, end);
    }
}
