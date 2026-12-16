using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Shared.Application;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace Aero.Flight.Application.OpsFlights.Queries;

public sealed class GetFlightsQueryHandler(IFlightDbContext db, ITenantContext tenantContext, IAeroConfigManager aeroConfig, TimeProvider clock)
    : IQueryHandler<GetFlightsQuery, PagedResult<MergedFlightRow>>
{
    private const string _defaultPageSizeConfigName = "Flights.DefaultPageSize";
    private const int _fallbackPageSize = 200;
    private const int _maxPageSize = 1000;

    private static readonly Expression<Func<ArrivalFlight, ArrivalRaw>> _toArrivalRaw = a => new ArrivalRaw(
        a.Id, a.DepartureFlightId, a.AirlineCode, a.FlightNumber, a.FlightDate, a.Status,
        a.Sta, a.Eta,
        a.OriginAirportCode, a.PreviousAirportCode,
        a.OpsGates.Where(g => g.Code != null).Select(g => g.Code!).ToList(),
        a.TerminalCode, a.AircraftCode, a.AircraftTypeCode, a.CountryType,
        a.OpsBelts.Where(b => b.Code != null).Select(b => b.Code!).ToList(),
        a.ParkPositions.Where(p => p.Code != null).Select(p => p.Code!).ToList());

    private static readonly Expression<Func<DepartureFlight, DepartureRaw>> _toDepartureRaw = d => new DepartureRaw(
        d.Id, d.ArrivalFlightId, d.AirlineCode, d.FlightNumber, d.FlightDate, d.Status,
        d.Std, d.Etd,
        d.DestinationAirportCode, d.NextAirportCode,
        d.OpsGates.Where(g => g.Code != null).Select(g => g.Code!).ToList(),
        d.TerminalCode, d.AircraftCode, d.AircraftTypeCode, d.CountryType,
        d.OpsCounters.Where(c => c.Code != null).Select(c => c.Code!).ToList(),
        d.ParkPositions.Where(p => p.Code != null).Select(p => p.Code!).ToList(),
        d.OpsBelts.Where(b => b.Code != null).Select(b => b.Code!).ToList());

    public async Task<PagedResult<MergedFlightRow>> HandleAsync(GetFlightsQuery query, CancellationToken ct)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var (fromDate, toDate) = FlightDateWindow.Resolve(
            query.FromDate, query.ToDate, await TodayAsync(ct),
            await aeroConfig.GetIntAsync(FlightDateWindow.DefaultDaysConfigName, FlightDateWindow.FallbackDefaultDays, ct),
            await aeroConfig.GetIntAsync(FlightDateWindow.MaxDaysConfigName, FlightDateWindow.FallbackMaxDays, ct));
        var pageSize = query.PageSize is { } requested and > 0
            ? Math.Min(requested, _maxPageSize)
            : await ResolveDefaultPageSizeAsync(ct);

        var filter = new FlightFilter(
            query.Directions, query.AirlineCode, query.Search, query.TerminalCodes, query.CountryTypes, query.Statuses, query.FlightTypeCodes);

        var arrivals = filter.IncludesArrivals
            ? await filter.Apply(db.Query<ArrivalFlight>()).Where(a => a.FlightDate >= fromDate && a.FlightDate <= toDate)
                .Select(_toArrivalRaw).ToListAsync(ct)
            : [];
        var departures = filter.IncludesDepartures
            ? await filter.Apply(db.Query<DepartureFlight>()).Where(d => d.FlightDate >= fromDate && d.FlightDate <= toDate)
                .Select(_toDepartureRaw).ToListAsync(ct)
            : [];

        await TopUpLinkedPartnersAsync(arrivals, departures, ct);

        var departureById = departures.ToDictionary(d => d.Id);
        var pairedDepartureIds = new HashSet<long>();

        var pairs = new List<PairedRow>(arrivals.Count + departures.Count);
        foreach (var a in arrivals)
        {
            var d = a.DepartureFlightId is { } depId && departureById.TryGetValue(depId, out var found) ? found : null;
            if (d is not null)
                pairedDepartureIds.Add(d.Id);
            pairs.Add(new PairedRow(a, d));
        }
        foreach (var d in departures.Where(d => !pairedDepartureIds.Contains(d.Id)))
            pairs.Add(new PairedRow(null, d));

        var ordered = pairs.OrderBy(p => p.Arrival?.Sta ?? p.Departure!.Std).ToList();

        var totalCount = ordered.Count;
        var homeAirportCode = (await tenantContext.GetSettingValueAsync(TenantInterfaceSettingConst.FlightHomeAirportKey, ct))!;
        var pageRows = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();
        var iataCodes = await IataCodesAsync(pageRows, ct);
        var arrivalShares = await CodeSharesAsync<OpsArrivalCodeShare>(pageRows.Select(p => p.Arrival?.Id), ct);
        var departureShares = await CodeSharesAsync<OpsDepartureCodeShare>(pageRows.Select(p => p.Departure?.Id), ct);
        var items = pageRows
            .Select(p => Combine(p.Arrival, p.Departure, homeAirportCode) with
            {
                ArrivalCodeShares = p.Arrival is { } arrival ? [.. arrivalShares[arrival.Id]] : null,
                DepartureCodeShares = p.Departure is { } departure ? [.. departureShares[departure.Id]] : null,
                ArrivalAirlineIataCode = p.Arrival is { } a ? iataCodes.GetValueOrDefault(a.AirlineCode) : null,
                DepartureAirlineIataCode = p.Departure is { } d ? iataCodes.GetValueOrDefault(d.AirlineCode) : null,
            })
            .ToList();

        return new PagedResult<MergedFlightRow>(items, page, pageSize, totalCount);
    }

    private async Task<ILookup<long, FlightCodeShare>> CodeSharesAsync<TCodeShare>(IEnumerable<long?> flightIds, CancellationToken ct)
        where TCodeShare : OpsCodeShare
    {
        var ids = flightIds.OfType<long>().ToList();
        var rows = await db.Query<TCodeShare>().Where(c => ids.Contains(c.FlightId)).OrderBy(c => c.Id)
            .Select(c => new { c.FlightId, c.AirlineCode, c.FlightNumber }).ToListAsync(ct);
        return rows.ToLookup(c => c.FlightId, c => new FlightCodeShare(c.AirlineCode, c.FlightNumber));
    }

    private async Task<Dictionary<string, string>> IataCodesAsync(List<PairedRow> rows, CancellationToken ct)
    {
        var codes = rows.SelectMany(p => new[] { p.Arrival?.AirlineCode, p.Departure?.AirlineCode }).OfType<string>().Distinct().ToList();
        var airlines = await db.Query<Airline>().Where(a => codes.Contains(a.Id)).Select(a => new { a.Id, a.IataCode }).ToListAsync(ct);
        return airlines.ToDictionary(a => a.Id, a => a.IataCode, StringComparer.OrdinalIgnoreCase);
    }

    // A linked partner may not independently match the filters (e.g. search matches the arrival's
    // flight number but not the departure's) — fetch it by id anyway so the merged row stays complete.
    private async Task TopUpLinkedPartnersAsync(List<ArrivalRaw> arrivals, List<DepartureRaw> departures, CancellationToken ct)
    {
        var departureIds = departures.Select(d => d.Id).ToHashSet();
        var missingDepartureIds = arrivals
            .Where(a => a.DepartureFlightId is { } id && !departureIds.Contains(id))
            .Select(a => a.DepartureFlightId!.Value)
            .Distinct()
            .ToList();
        if (missingDepartureIds.Count > 0)
        {
            var topUp = await db.Query<DepartureFlight>()
                .Where(d => missingDepartureIds.Contains(d.Id))
                .Select(_toDepartureRaw)
                .ToListAsync(ct);
            departures.AddRange(topUp);
        }

        var arrivalIds = arrivals.Select(a => a.Id).ToHashSet();
        var missingArrivalIds = departures
            .Where(d => d.ArrivalFlightId is { } id && !arrivalIds.Contains(id))
            .Select(d => d.ArrivalFlightId!.Value)
            .Distinct()
            .ToList();
        if (missingArrivalIds.Count > 0)
        {
            var topUp = await db.Query<ArrivalFlight>()
                .Where(a => missingArrivalIds.Contains(a.Id))
                .Select(_toArrivalRaw)
                .ToListAsync(ct);
            arrivals.AddRange(topUp);
        }
    }

    // A departure's Origin and an arrival's Destination are never stored explicitly — in a
    // single-airport AODB they're always this tenant's own airport, so a single-sided row fills
    // in the missing side with the home airport code rather than leaving it blank.
    private static MergedFlightRow Combine(ArrivalRaw? a, DepartureRaw? d, string homeAirportCode) => new(
        a?.Id, d?.Id,
        FlightCodeFormatter.Format(a?.FlightNumber, d?.FlightNumber),
        a?.AirlineCode, a?.FlightNumber, d?.AirlineCode, d?.FlightNumber,
        a?.FlightDate ?? d!.FlightDate,
        a?.Status, d?.Status,
        a?.Sta, a?.Eta, d?.Std, d?.Etd,
        a?.AircraftCode ?? d?.AircraftCode,
        a?.OriginAirportCode ?? homeAirportCode, d?.DestinationAirportCode ?? homeAirportCode,
        ResourceRangeFormatter.Format(Join(a?.Gates)), ResourceRangeFormatter.Format(Join(d?.Gates)),
        a?.TerminalCode, d?.TerminalCode,
        a?.AircraftTypeCode, d?.AircraftTypeCode,
        ResourceRangeFormatter.Format(Join(a?.BaggageBelts)), ResourceRangeFormatter.Format(Join(d?.Counters)),
        ResourceRangeFormatter.Format(Join(a?.ParkPositions)), ResourceRangeFormatter.Format(Join(d?.ParkPositions)),
        ResourceRangeFormatter.Format(Join(d?.Belts)),
        a?.CountryType, d?.CountryType,
        PreviousAirportCode: a?.PreviousAirportCode, NextAirportCode: d?.NextAirportCode);

    private static string? Join(List<string>? codes) => codes is null || codes.Count == 0 ? null : string.Join(",", codes);

    // The airport's date, not the server's: Display.TimeZone is the tenant's time zone.
    private async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var zoneId = await aeroConfig.GetAsync("Display.TimeZone", ct);
        var zone = zoneId is not null && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var found) ? found : TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    private async Task<int> ResolveDefaultPageSizeAsync(CancellationToken ct)
    {
        var parsed = await aeroConfig.GetIntAsync(_defaultPageSizeConfigName, _fallbackPageSize, ct);
        return parsed > 0 ? parsed : _fallbackPageSize;
    }

    private sealed record ArrivalRaw(
        long Id, long? DepartureFlightId, string AirlineCode, string FlightNumber, DateOnly FlightDate,
        string Status, DateTimeOffset Sta, DateTimeOffset? Eta, string OriginAirportCode, string PreviousAirportCode,
        List<string> Gates, string? TerminalCode, string? AircraftCode, string? AircraftTypeCode, string? CountryType, List<string> BaggageBelts,
        List<string> ParkPositions);

    private sealed record DepartureRaw(
        long Id, long? ArrivalFlightId, string AirlineCode, string FlightNumber, DateOnly FlightDate,
        string Status, DateTimeOffset Std, DateTimeOffset? Etd, string DestinationAirportCode, string NextAirportCode,
        List<string> Gates, string? TerminalCode, string? AircraftCode, string? AircraftTypeCode, string? CountryType, List<string> Counters,
        List<string> ParkPositions, List<string> Belts);

    private sealed record PairedRow(ArrivalRaw? Arrival, DepartureRaw? Departure);
}
