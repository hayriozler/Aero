using Aero.Flight.Domain.Ops;
namespace Aero.Flight.Domain.SeasonalFlightSchedules;

public sealed class SeasonalFlightScheduleArrivalFlight : SeasonalFlightScheduleFlight
{
    public DateTimeOffset Sta { get; private set; }
    public DateTimeOffset PeriodBegin { get; private set; }
    public DateTimeOffset PeriodEnd { get; private set; }
    public string OriginAirportCode { get; private set; } = string.Empty;
    // The last stop before this airport; the origin itself for a direct flight.
    public string PreviousAirportCode { get; private set; } = string.Empty;
    public int? LinkedDepartureFlightId { get; private set; }

    private SeasonalFlightScheduleArrivalFlight() { }

    private SeasonalFlightScheduleArrivalFlight(string scheduleSeasonCode, string airlineCode, string flightNumber,
        DateTimeOffset sta, DateTimeOffset periodBegin, DateTimeOffset periodEnd, string? originAirportCode, string countryType)
        : base(scheduleSeasonCode, airlineCode, flightNumber, countryType)
    {
        Sta = sta;
        PeriodBegin = periodBegin;
        PeriodEnd = periodEnd;
        (OriginAirportCode, PreviousAirportCode) = RouteAirports.Fill(originAirportCode, null, "origin", "previous airport");
    }

    public static SeasonalFlightScheduleArrivalFlight Create(string scheduleSeasonCode, string airlineCode, string flightNumber,
        DateTimeOffset sta, DateTimeOffset periodBegin, DateTimeOffset periodEnd, string? originAirportCode, string countryType)
        => new(scheduleSeasonCode, airlineCode, flightNumber, sta, periodBegin, periodEnd, originAirportCode, countryType);

    public void UpdateSta(DateTimeOffset sta) => Sta = sta;

    public void UpdatePeriod(DateTimeOffset periodBegin, DateTimeOffset periodEnd)
    {
        PeriodBegin = periodBegin;
        PeriodEnd = periodEnd;
    }

    public void UpdateOrigin(string? originAirportCode, string? previousAirportCode = null)
        => (OriginAirportCode, PreviousAirportCode) = RouteAirports.Fill(originAirportCode, previousAirportCode, "origin", "previous airport");

    public void LinkDepartureFlight(int departureFlightId) => LinkedDepartureFlightId = departureFlightId;
}
