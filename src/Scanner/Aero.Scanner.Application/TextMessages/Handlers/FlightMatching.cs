using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// How an event of the parser finds its BRS flight. A message carries the departure date at the origin; the parser resolves it to a
/// full date (FlightDay). An event without one is matched on the ddMMM text alone, which does not tell the years apart. A flight
/// without a local date (written before the backfill ran) is also matched on the text.
/// </summary>
public static class FlightMatching
{
    // Arrivals have their own local date: the day before the departure date (date line) up to two days after it (long flights).
    private const int _daysBeforeDeparture = 1;
    private const int _daysAfterDeparture = 2;

    /// <summary>The departure flights of this airline and number that leave on the date of the message.</summary>
    public static IQueryable<DepartureFlight> Departing(this IQueryable<DepartureFlight> flights,
        string airlineCode, string flightNumber, DateOnly? flightDay, string flightDate)
    {
        var number = FlightNumbers.Canonical(airlineCode, flightNumber);
        flights = flights.Where(f => f.AirlineCode == airlineCode && f.FlightNumber == number);
        return flightDay is { } day
            ? flights.Where(f => f.FlightLocalDate == day || (f.FlightLocalDate == null && f.FlightIataDate == flightDate))
            : flights.Where(f => f.FlightIataDate == flightDate);
    }

    /// <summary>
    /// Of the arrivals <see cref="ArrivingAsync"/> found, those on the configured number of days after the departure date. None when
    /// that arrival is not in the BRS: a neighbouring date is another day's flight. A date that cannot be compared (an event without a
    /// full date, a flight without a local date) is only taken for an offset of 0, where the ddMMM text already says the same.
    /// </summary>
    public static IReadOnlyList<ArrivalFlight> DaysAfterDeparture(this IReadOnlyList<ArrivalFlight> arrivals, DateOnly? departureDay, int days) =>
        [.. arrivals.Where(f => f.FlightLocalDate is { } local && departureDay is { } day ? local.DayNumber - day.DayNumber == days : days == 0)];

    /// <summary>
    /// The arrival flights the inbound flight of the event can be, the best first: the arrival date nearest to the departure date,
    /// then the one whose origin or previous airport is the inbound origin, then the later date.
    /// </summary>
    public static async Task<IReadOnlyList<ArrivalFlight>> ArrivingAsync(this IQueryable<ArrivalFlight> flights,
        ArrivalBaggageEventResponse e, CancellationToken ct)
    {
        var number = FlightNumbers.Canonical(e.AirlineCode, e.FlightNumber);
        flights = flights.Where(f => f.AirlineCode == e.AirlineCode && f.FlightNumber == number);
        if (e.FlightDay is { } day)
        {
            var from = day.AddDays(-_daysBeforeDeparture);
            var to = day.AddDays(_daysAfterDeparture);
            flights = flights.Where(f => (f.FlightLocalDate >= from && f.FlightLocalDate <= to)
                || (f.FlightLocalDate == null && f.FlightIataDate == e.FlightDate));
        }
        else
            flights = flights.Where(f => f.FlightIataDate == e.FlightDate);

        var found = await flights.ToListAsync(ct);
        return [.. found
            .OrderBy(f => Math.Abs(DaysAfter(f, e.FlightDay)))
            .ThenByDescending(f => IsFrom(f, e.Origin))
            .ThenByDescending(f => DaysAfter(f, e.FlightDay))];
    }

    private static int DaysAfter(ArrivalFlight flight, DateOnly? day) =>
        flight.FlightLocalDate is { } local && day is { } departure ? local.DayNumber - departure.DayNumber : 0;

    private static bool IsFrom(ArrivalFlight flight, string? origin) =>
        !string.IsNullOrWhiteSpace(origin)
        && (string.Equals(flight.OriginAirport, origin, StringComparison.OrdinalIgnoreCase)
            || string.Equals(flight.PreviousAirport, origin, StringComparison.OrdinalIgnoreCase));
}
