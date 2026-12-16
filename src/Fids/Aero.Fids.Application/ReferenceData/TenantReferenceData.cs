using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.ReferenceData;
using System.Text.Json;

namespace Aero.Fids.Application.ReferenceData;

/// <summary>
/// An immutable snapshot of one tenant's reference data. A change produces a new snapshot, so readers never
/// see a half-applied update. Airports and airlines are found by their code, IATA code or ICAO code.
/// </summary>
public sealed class TenantReferenceData(
    IReadOnlyList<AirportInfo> airports, IReadOnlyList<AirlineInfo> airlines, IReadOnlyList<CountryInfo> countries,
    IReadOnlyList<TerminalInfo> terminals, IReadOnlyDictionary<string, IReadOnlyList<ResourceInfo>> resourcesByDisplayType)
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static readonly TenantReferenceData Empty = new([], [], [], [], new Dictionary<string, IReadOnlyList<ResourceInfo>>());

    private readonly Dictionary<string, AirportInfo> _airportsByAnyCode = IndexByAnyCode(airports, a => [a.Code, a.IataCode, a.IcaoCode]);
    private readonly Dictionary<string, AirlineInfo> _airlinesByAnyCode = IndexByAnyCode(airlines, a => [a.Code, a.IataCode, a.IcaoCode]);
    private readonly Dictionary<string, CountryInfo> _countries =
        countries.DistinctBy(c => c.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TerminalInfo> _terminals =
        terminals.DistinctBy(t => t.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AirportInfo> Airports { get; } = airports;
    public IReadOnlyList<AirlineInfo> Airlines { get; } = airlines;
    public IReadOnlyList<CountryInfo> Countries { get; } = countries;
    public IReadOnlyList<TerminalInfo> Terminals { get; } = terminals;

    // Keyed by DisplayClientTypes (Gate, Counter, ArrivalBelt, DepartureBelt, Spot).
    public IReadOnlyDictionary<string, IReadOnlyList<ResourceInfo>> ResourcesByDisplayType { get; } = resourcesByDisplayType;

    public AirportInfo? FindAirport(string? code) => code is not null && _airportsByAnyCode.TryGetValue(code, out var a) ? a : null;

    public AirlineInfo? FindAirline(string? code) => code is not null && _airlinesByAnyCode.TryGetValue(code, out var a) ? a : null;

    public CountryInfo? FindCountry(string? code) => code is not null && _countries.TryGetValue(code, out var c) ? c : null;

    public TerminalInfo? FindTerminal(string? code) => code is not null && _terminals.TryGetValue(code, out var t) ? t : null;

    public IReadOnlyList<ResourceInfo> ResourcesOf(string displayType) =>
        ResourcesByDisplayType.TryGetValue(displayType, out var list) ? list : [];

    public ResourceInfo? FindResource(string displayType, string? code) =>
        code is null ? null : ResourcesOf(displayType).FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The flight with the names screens show: route airport, its country, and the airline of each designator.</summary>
    public FidsFlight Enrich(FidsFlight flight)
    {
        var airport = FindAirport(flight.RouteAirportCode);
        var designators = DesignatorsOf(flight);
        return flight with
        {
            RouteAirportName = NameOf(airport?.DisplayName, airport?.Name),
            RouteCountryName = FindCountry(airport?.CountryCode)?.Name,
            AirlineName = designators.Count > 0 ? designators[0].AirlineName : null,
            Designators = designators,
            RouteAirports = RouteAirportsOf(flight),
        };
    }

    // Like RouteAirportsOf: the same list when no name changed.
    private IReadOnlyList<FidsFlightDesignator> DesignatorsOf(FidsFlight flight)
    {
        var designators = flight.Designators.Select(d =>
        {
            var airline = FindAirline(d.AirlineCode);
            return d with { AirlineName = NameOf(airline?.DisplayName, airline?.Name) };
        }).ToList();
        return flight.Designators.SequenceEqual(designators) ? flight.Designators : designators;
    }

    // The list the flight already has when nothing in it changed: a flight is compared by its list reference, and a
    // refresh counts only the flights that really changed.
    private IReadOnlyList<FidsRouteAirport> RouteAirportsOf(FidsFlight flight)
    {
        var airports = flight.RouteCodes().Select(RouteAirportOf).ToList();
        return flight.RouteAirports is { } current && current.SequenceEqual(airports) ? current : airports;
    }

    private FidsRouteAirport RouteAirportOf(string code)
    {
        var airport = FindAirport(code);
        return new FidsRouteAirport(code, NameOf(airport?.DisplayName, airport?.Name), FindCountry(airport?.CountryCode)?.Name);
    }

    /// <summary>A new snapshot with one created, updated or deleted record applied. Unknown entities change nothing.</summary>
    public TenantReferenceData With(string entity, string operation, string code, JsonElement? data)
    {
        var deleted = string.Equals(operation, "deleted", StringComparison.OrdinalIgnoreCase) || data is not { ValueKind: JsonValueKind.Object };
        return entity switch
        {
            ReferenceEntities.Airport => new(Replace(Airports, a => a.Code, code, deleted ? null : Read<AirportInfo>(data)), Airlines, Countries, Terminals, ResourcesByDisplayType),
            ReferenceEntities.Airline => new(Airports, Replace(Airlines, a => a.Code, code, deleted ? null : Read<AirlineInfo>(data)), Countries, Terminals, ResourcesByDisplayType),
            ReferenceEntities.Country => new(Airports, Airlines, Replace(Countries, c => c.Code, code, deleted ? null : Read<CountryInfo>(data)), Terminals, ResourcesByDisplayType),
            ReferenceEntities.Terminal => new(Airports, Airlines, Countries, Replace(Terminals, t => t.Code, code, deleted ? null : Read<TerminalInfo>(data)), ResourcesByDisplayType),
            _ when DisplayTypeFor(entity) is { } displayType => new(Airports, Airlines, Countries, Terminals,
                new Dictionary<string, IReadOnlyList<ResourceInfo>>(ResourcesByDisplayType, StringComparer.OrdinalIgnoreCase)
                {
                    [displayType] = Replace(ResourcesOf(displayType), r => r.Code, code, deleted ? null : Read<ResourceInfo>(data)),
                }),
            _ => this,
        };
    }

    public static string? DisplayTypeFor(string entity) => entity switch
    {
        ReferenceEntities.Gate => DisplayClientTypes.Gate,
        ReferenceEntities.Counter => DisplayClientTypes.Counter,
        ReferenceEntities.ArrivalBelt => DisplayClientTypes.ArrivalBelt,
        ReferenceEntities.DepartureBelt => DisplayClientTypes.DepartureBelt,
        ReferenceEntities.ParkPosition => DisplayClientTypes.Spot,
        _ => null,
    };

    private static string? NameOf(string? displayName, string? name) =>
        !string.IsNullOrWhiteSpace(displayName) ? displayName : string.IsNullOrWhiteSpace(name) ? null : name;

    private static T? Read<T>(JsonElement? data) where T : class => data?.Deserialize<T>(_json);

    private static IReadOnlyList<T> Replace<T>(IReadOnlyList<T> items, Func<T, string> codeOf, string code, T? replacement)
    {
        var list = items.Where(i => !string.Equals(codeOf(i), code, StringComparison.OrdinalIgnoreCase)).ToList();
        if (replacement is not null)
            list.Add(replacement);
        return list;
    }

    // The record's own code wins over another record's IATA or ICAO code.
    private static Dictionary<string, T> IndexByAnyCode<T>(IReadOnlyList<T> items, Func<T, string?[]> codesOf)
    {
        var index = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            foreach (var code in codesOf(item).Skip(1))
            {
                if (!string.IsNullOrWhiteSpace(code))
                    index.TryAdd(code, item);
            }
        }

        foreach (var item in items)
        {
            if (codesOf(item)[0] is { Length: > 0 } own)
                index[own] = item;
        }

        return index;
    }
}
