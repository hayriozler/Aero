using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Metadatas;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights;

public interface IFlightCountryTypeResolver
{
    Task<string> ResolveAsync(IEnumerable<string?> airportCodes, CancellationToken ct);
}
public sealed class FlightCountryTypeResolver(IFlightDbContext db)
    : IFlightCountryTypeResolver
{
    private readonly Dictionary<string, string> _resolved = [];

    public async Task<string> ResolveAsync(IEnumerable<string?> airportCodes, CancellationToken ct)
    {
        var codes = airportCodes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codes.Count == 0)
            throw new ArgumentException("No valid airport codes provided.", nameof(airportCodes));

        // Scoped, so remembered for one request or job run: a schedule run resolves the same routes many times.
        var key = string.Join(',', codes.Select(c => c?.ToUpperInvariant()).Order(StringComparer.Ordinal));
        if (_resolved.TryGetValue(key, out var known))
            return known;

        // One query: each airport with its country's type, if it has one.
        var airports = await (
            from airport in db.Query<Airport>()
            where codes.Contains(airport.Id)
            join country in db.Query<Country>() on airport.CountryCode equals country.Id into countries
            from country in countries.DefaultIfEmpty()
            join countryType in db.Query<CountryType>() on country.CountryTypeCode equals countryType.Code into countryTypes
            from countryType in countryTypes.DefaultIfEmpty()
            select new { airport.Id, CountryTypeCode = countryType != null ? countryType.Code : null, Severity = countryType != null ? (int?)countryType.Severity : null })
            .ToListAsync(ct);

        var missing = codes.Except(airports.Select(a => a.Id), StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
            throw new KeyNotFoundException($"Airport code(s) not found in Metadata data: {string.Join(", ", missing)}.");

        var worst = airports
            .Where(a => a.CountryTypeCode is not null)
            .OrderByDescending(a => a.Severity)
            .Select(a => a.CountryTypeCode)
            .FirstOrDefault()
            ?? throw new InvalidOperationException($"None of the airports {string.Join(", ", codes)} has a country with a country type.");
        _resolved[key] = worst;
        return worst;
    }
}
