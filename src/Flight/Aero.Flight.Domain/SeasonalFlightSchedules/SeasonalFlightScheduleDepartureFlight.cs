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
        DateTimeOffset std, DateTimeOffset periodBegin, DateTimeOffset periodEnd, string destinationAirportCode, string countryType)
        : base(scheduleSeasonCode, airlineCode, flightNumber, countryType)
    {
        Std = std;
        PeriodBegin = periodBegin;
        PeriodEnd = periodEnd;
        DestinationAirportCode = destinationAirportCode;
        NextAirportCode = destinationAirportCode;
    }

    public static SeasonalFlightScheduleDepartureFlight Create(string scheduleSeasonCode, string airlineCode, string flightNumber,
        DateTimeOffset std, DateTimeOffset periodBegin, DateTimeOffset periodEnd, string destinationAirportCode, string countryType)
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

    public void UpdateDestination(string destinationAirportCode, string? nextAirportCode = null)
    {
        DestinationAirportCode = destinationAirportCode;
        NextAirportCode = string.IsNullOrWhiteSpace(nextAirportCode) ? destinationAirportCode : nextAirportCode;
    }

    public void LinkArrivalFlight(int arrivalFlightId) => LinkedArrivalFlightId = arrivalFlightId;
}
