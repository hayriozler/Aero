using Aero.Flight.Domain.Ops;
namespace Aero.Flight.Domain.SeasonalFlightSchedules;

public sealed class SeasonalFlightScheduleDepartureFlight : SeasonalFlightScheduleFlight
{
    public DateTimeOffset Std { get; private set; }
    public DateTimeOffset? Ptd { get; private set; }
    public DateTimeOffset PeriodBegin { get; private set; }
    public DateTimeOffset PeriodEnd { get; private set; }
    // The final destination.
    public string DestinationAirportCode { get; private set; } = string.Empty;
    // The next stop after this airport; the destination itself for a direct flight.
    public string NextAirportCode { get; private set; } = string.Empty;
    public int? LinkedArrivalFlightId { get; private set; }

    private SeasonalFlightScheduleDepartureFlight() { }

    private SeasonalFlightScheduleDepartureFlight(string scheduleSeasonCode, string airlineCode, string flightNumber,
        DateTimeOffset std, DateTimeOffset periodBegin, DateTimeOffset periodEnd, string? destinationAirportCode, string countryType)
        : base(scheduleSeasonCode, airlineCode, flightNumber, countryType)
    {
        Std = std;
        PeriodBegin = periodBegin;
        PeriodEnd = periodEnd;
        (DestinationAirportCode, NextAirportCode) = RouteAirports.Fill(destinationAirportCode, null, "final destination", "next airport");
    }

    public static SeasonalFlightScheduleDepartureFlight Create(string scheduleSeasonCode, string airlineCode, string flightNumber,
        DateTimeOffset std, DateTimeOffset periodBegin, DateTimeOffset periodEnd, string? destinationAirportCode, string countryType)
        => new(scheduleSeasonCode, airlineCode, flightNumber, std, periodBegin, periodEnd, destinationAirportCode, countryType);

    public void UpdateStd(DateTimeOffset std, DateTimeOffset? ptd = null)
    {
        Std = std;
        Ptd = ptd;
    }

    public void UpdatePeriod(DateTimeOffset periodBegin, DateTimeOffset periodEnd)
    {
        PeriodBegin = periodBegin;
        PeriodEnd = periodEnd;
    }

    public void UpdateDestination(string? destinationAirportCode, string? nextAirportCode = null)
        => (DestinationAirportCode, NextAirportCode) = RouteAirports.Fill(destinationAirportCode, nextAirportCode, "final destination", "next airport");

    public void LinkArrivalFlight(int arrivalFlightId) => LinkedArrivalFlightId = arrivalFlightId;
}
