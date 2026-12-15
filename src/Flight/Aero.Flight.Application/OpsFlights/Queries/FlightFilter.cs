using Aero.Flight.Domain.Ops;

namespace Aero.Flight.Application.OpsFlights.Queries;

// The Movements filters; the Gantt applies the same ones, so both show the same flights.
public sealed record FlightFilter(
    IReadOnlyList<string>? Directions = null,
    string? AirlineCode = null,
    string? Search = null,
    IReadOnlyList<string>? TerminalCodes = null,
    IReadOnlyList<string>? CountryTypes = null,
    IReadOnlyList<string>? Statuses = null,
    IReadOnlyList<string>? FlightTypeCodes = null)
{
    public static readonly FlightFilter None = new();

    // The country type "A" means all of them, so asking for it asks for no country type filter.
    public const string AllCountryTypes = "A";

    private bool NarrowsCountryTypes => CountryTypes is { Count: > 0 } && !CountryTypes.Contains(AllCountryTypes, StringComparer.OrdinalIgnoreCase);

    public bool IncludesArrivals => Directions is not { Count: > 0 } || Directions.Contains("Arrival", StringComparer.OrdinalIgnoreCase);
    public bool IncludesDepartures => Directions is not { Count: > 0 } || Directions.Contains("Departure", StringComparer.OrdinalIgnoreCase);

    public bool IsEmpty =>
        Directions is not { Count: > 0 } && string.IsNullOrWhiteSpace(AirlineCode) && string.IsNullOrWhiteSpace(Search)
        && TerminalCodes is not { Count: > 0 } && !NarrowsCountryTypes && Statuses is not { Count: > 0 }
        && FlightTypeCodes is not { Count: > 0 };

    // With Directions, the side that is not wanted matches nothing.
    public IQueryable<ArrivalFlight> Arrivals(IQueryable<ArrivalFlight> source) =>
        IncludesArrivals ? Apply(source) : source.Where(_ => false);

    public IQueryable<DepartureFlight> Departures(IQueryable<DepartureFlight> source) =>
        IncludesDepartures ? Apply(source) : source.Where(_ => false);

    public IQueryable<TFlight> Apply<TFlight>(IQueryable<TFlight> source) where TFlight : OpsFlight
    {
        if (!string.IsNullOrWhiteSpace(AirlineCode))
        {
            var code = AirlineCode.ToUpperInvariant();
            source = source.Where(f => f.AirlineCode.Equals(code));
        }

        if (!string.IsNullOrWhiteSpace(Search))
        {
            var search = Search.ToUpperInvariant();
            source = source.Where(f => f.FlightNumber.Contains(search));
        }

        if (TerminalCodes is { Count: > 0 })
        {
            var terminals = TerminalCodes.Select(t => t.ToUpperInvariant()).ToList();
            source = source.Where(f => f.TerminalCode != null && terminals.Contains(f.TerminalCode.ToUpper()));
        }

        if (NarrowsCountryTypes)
        {
            var countryTypes = CountryTypes!.Select(c => c.ToUpperInvariant()).ToList();
            source = source.Where(f => f.CountryType != null && countryTypes.Contains(f.CountryType.ToUpper()));
        }

        if (Statuses is { Count: > 0 })
        {
            var statuses = Statuses;
            source = source.Where(f => statuses.Contains(f.Status));
        }

        if (FlightTypeCodes is { Count: > 0 })
        {
            var flightTypes = FlightTypeCodes;
            source = source.Where(f => flightTypes.Contains(f.FlightTypeCode));
        }

        return source;
    }
}
