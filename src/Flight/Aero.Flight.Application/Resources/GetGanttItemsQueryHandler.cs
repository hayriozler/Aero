using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Metadatas;
using Aero.Shared.Application;
using Aero.Shared.Application.Managers;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.Resources;

// Each branch below fetches arrivals/departures as two independent, flat (translatable) queries
// and concatenates them in memory rather than via IQueryable.Concat — EF Core cannot translate a
// Concat/Union once either side requires any client evaluation, regardless of how simple the
// projected columns are (see GetFlightsQueryHandler for the same fix, hit first).
public sealed class GetGanttItemsQueryHandler(IFlightDbContext db, IAeroConfigManager aeroConfig)
    : IQueryHandler<GetGanttItemsQuery, IReadOnlyList<GanttItem>>
{
    public Task<IReadOnlyList<GanttItem>> HandleAsync(GetGanttItemsQuery query, CancellationToken ct)
        => query.ResourceType.ToLowerInvariant() switch
        {
            "gate" => GetGateItemsAsync(query, ct),
            "counter" => GetCounterItemsAsync(query, ct),
            "arrivalbelt" => GetArrivalBeltItemsAsync(query, ct),
            "departurebelt" => GetDepartureBeltItemsAsync(query, ct),
            "parkposition" => GetParkPositionItemsAsync(query, ct),
            _ => Task.FromResult<IReadOnlyList<GanttItem>>([]),
        };

    private async Task<IReadOnlyList<GanttItem>> GetGateItemsAsync(GetGanttItemsQuery query, CancellationToken ct)
    {
        var (start, end) = RangeOf(query);
        var arrivals = await Arrivals(query).SelectMany(f => f.OpsGates.Where(g => g.Code != null && (g.BeginActual ?? g.BeginPlan) <= end && (g.EndActual ?? g.EndPlan) >= start), (f, g) => new RawItem(
            g.Id, f.Id, g.Code, g.BeginActual ?? g.BeginPlan, g.EndActual ?? g.EndPlan,
            f.AirlineCode, f.FlightNumber, null, null, "Arrival", g.StatusCode)).ToListAsync(ct);
        var departures = await Departures(query).SelectMany(f => f.OpsGates.Where(g => g.Code != null && (g.BeginActual ?? g.BeginPlan) <= end && (g.EndActual ?? g.EndPlan) >= start), (f, g) => new RawItem(
            g.Id, f.Id, g.Code, g.BeginActual ?? g.BeginPlan, g.EndActual ?? g.EndPlan,
            null, null, f.AirlineCode, f.FlightNumber, "Departure", g.StatusCode)).ToListAsync(ct);

        return await MaterializeAsync("Gate", arrivals.Concat(departures), query, ct);
    }

    private async Task<IReadOnlyList<GanttItem>> GetCounterItemsAsync(GetGanttItemsQuery query, CancellationToken ct)
    {
        var (start, end) = RangeOf(query);
        var items = await Departures(query).SelectMany(f => f.OpsCounters.Where(c => c.Code != null && (c.BeginActual ?? c.BeginPlan) <= end && (c.EndActual ?? c.EndPlan) >= start), (f, c) => new RawItem(
            c.Id, f.Id, c.Code, c.BeginActual ?? c.BeginPlan, c.EndActual ?? c.EndPlan,
            null, null, f.AirlineCode, f.FlightNumber, "Departure", c.StatusCode)).ToListAsync(ct);

        return await MaterializeAsync("Counter", items, query, ct);
    }

    private async Task<IReadOnlyList<GanttItem>> GetArrivalBeltItemsAsync(GetGanttItemsQuery query, CancellationToken ct)
    {
        var (start, end) = RangeOf(query);
        var items = await Arrivals(query).SelectMany(f => f.OpsBelts.Where(b => b.Code != null && (b.BeginActual ?? b.BeginPlan) <= end && (b.EndActual ?? b.EndPlan) >= start), (f, b) => new RawItem(
            b.Id, f.Id, b.Code, b.BeginActual ?? b.BeginPlan, b.EndActual ?? b.EndPlan,
            f.AirlineCode, f.FlightNumber, null, null, "Arrival", b.StatusCode)).ToListAsync(ct);

        return await MaterializeAsync("ArrivalBelt", items, query, ct);
    }

    private async Task<IReadOnlyList<GanttItem>> GetDepartureBeltItemsAsync(GetGanttItemsQuery query, CancellationToken ct)
    {
        var (start, end) = RangeOf(query);
        var items = await Departures(query).SelectMany(f => f.OpsBelts.Where(b => b.Code != null && (b.BeginActual ?? b.BeginPlan) <= end && (b.EndActual ?? b.EndPlan) >= start), (f, b) => new RawItem(
            b.Id, f.Id, b.Code, b.BeginActual ?? b.BeginPlan, b.EndActual ?? b.EndPlan,
            null, null, f.AirlineCode, f.FlightNumber, "Departure", b.StatusCode)).ToListAsync(ct);

        return await MaterializeAsync("DepartureBelt", items, query, ct);
    }

    private async Task<IReadOnlyList<GanttItem>> GetParkPositionItemsAsync(GetGanttItemsQuery query, CancellationToken ct)
    {
        var (start, end) = RangeOf(query);
        // A turnaround row carries both leg ids — the arrival leg is used as the "owning" flight for
        // move/resize interactions since ResourceGantt only offers one flightId+direction per bar.
        var positions = db.Query<OpsFlightParkPosition>();
        if (query.Filter is { IsEmpty: false })
        {
            var arrivals = Arrivals(query);
            var departures = Departures(query);
            positions = positions.Where(s =>
                (s.ArrivalFlightId != null && arrivals.Any(a => a.Id == s.ArrivalFlightId))
                || (s.DepartureFlightId != null && departures.Any(d => d.Id == s.DepartureFlightId)));
        }

        var items = await positions
            .Where(s => s.Code != null && (s.BeginActual ?? s.BeginPlan) <= end && (s.EndActual ?? s.EndPlan) >= start)
            .Select(s => new RawItem(
            s.Id, (s.ArrivalFlightId ?? s.DepartureFlightId) ?? 0, s.Code, s.BeginActual ?? s.BeginPlan, s.EndActual ?? s.EndPlan,
            s.ArrivalFlight != null ? s.ArrivalFlight.AirlineCode : null,
            s.ArrivalFlight != null ? s.ArrivalFlight.FlightNumber : null,
            s.DepartureFlight != null ? s.DepartureFlight.AirlineCode : null,
            s.DepartureFlight != null ? s.DepartureFlight.FlightNumber : null,
            s.ArrivalFlightId != null && s.DepartureFlightId != null
                ? "Turnaround"
                : s.ArrivalFlightId != null ? "Arrival" : "Departure", null)).ToListAsync(ct);

        return await MaterializeAsync("ParkPosition", items, query, ct);
    }

    private IQueryable<ArrivalFlight> Arrivals(GetGanttItemsQuery query) => (query.Filter ?? FlightFilter.None).Arrivals(db.Query<ArrivalFlight>());

    private IQueryable<DepartureFlight> Departures(GetGanttItemsQuery query) => (query.Filter ?? FlightFilter.None).Departures(db.Query<DepartureFlight>());

    // The days shown, in UTC. Every query filters on it in SQL, so only the resources in view are read.
    private static (DateTimeOffset Start, DateTimeOffset End) RangeOf(GetGanttItemsQuery query) => (
        new DateTimeOffset(query.FromDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        new DateTimeOffset(query.ToDate.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero));

    private const string _defaultOpenColor = "#16a34a";
    private const string _defaultClosedColor = "#dc2626";

    // The value ends up in a style attribute, so only a hex color or a color name is accepted.
    private async Task<string> ColorAsync(string name, string fallback, CancellationToken ct)
    {
        var value = (await aeroConfig.GetAsync(name, ct))?.Trim();
        return value is { Length: > 0 } && _colorPattern.IsMatch(value) ? value : fallback;
    }

    private static readonly System.Text.RegularExpressions.Regex _colorPattern =
        new("^(#[0-9a-fA-F]{3,8}|[a-zA-Z]{3,20})$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private async Task<(HashSet<string> Open, HashSet<string> Closed)> StatusCodesAsync(string resourceType, CancellationToken ct)
    {
        var statuses = resourceType switch
        {
            "Gate" => await ToStatusesAsync(db.Query<GateStatus>(), ct),
            "Counter" => await ToStatusesAsync(db.Query<CounterStatus>(), ct),
            "ArrivalBelt" => await ToStatusesAsync(db.Query<ArrivalBeltStatus>(), ct),
            "DepartureBelt" => await ToStatusesAsync(db.Query<DepartureBeltStatus>(), ct),
            _ => [],
        };

        return (
            statuses.Where(s => s.IsOpenValue).Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase),
            statuses.Where(s => s.IsCloseValue).Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private static async Task<List<(string Code, bool IsOpenValue, bool IsCloseValue)>> ToStatusesAsync<T>(IQueryable<T> query, CancellationToken ct)
        where T : class, IResourceStatus =>
        [.. (await query.AsNoTracking().ToListAsync(ct)).Select(s => (s.Code, s.IsOpenValue, s.IsCloseValue))];

    private static string? StateOf(string? statusCode, HashSet<string> open, HashSet<string> closed) =>
        statusCode is null ? null : open.Contains(statusCode) ? "Open" : closed.Contains(statusCode) ? "Closed" : null;

    private async Task<IReadOnlyList<GanttItem>> MaterializeAsync(string resourceType, IEnumerable<RawItem> source, GetGanttItemsQuery query, CancellationToken ct)
    {
        var (openCodes, closedCodes) = await StatusCodesAsync(resourceType, ct);
        var openColor = await ColorAsync("Gantt.Resource.OpenColor", _defaultOpenColor, ct);
        var closedColor = await ColorAsync("Gantt.Resource.ClosedColor", _defaultClosedColor, ct);

        // The queries already keep to the range; null times cannot reach here, but the filter states what a bar needs.
        var (rangeStart, rangeEnd) = RangeOf(query);

        return [.. source
            .Where(r => r.Code != null && r.Start != null && r.End != null && r.Start <= rangeEnd && r.End >= rangeStart)
            .Select(r => new GanttItem(
                r.ResourceId, r.FlightId, resourceType, r.Code!, r.Start!.Value, r.End!.Value,
                FlightCodeFormatter.Format(r.ArrivalFlightNumber, r.DepartureFlightNumber),
                r.Direction,
                StateOf(r.StatusCode, openCodes, closedCodes),
                StateOf(r.StatusCode, openCodes, closedCodes) switch { "Open" => openColor, "Closed" => closedColor, _ => null }))];
    }

    private sealed record RawItem(
        long ResourceId,
        long FlightId,
        string? Code,
        DateTimeOffset? Start,
        DateTimeOffset? End,
        string? ArrivalAirlineCode,
        string? ArrivalFlightNumber,
        string? DepartureAirlineCode,
        string? DepartureFlightNumber,
        string Direction,
        string? StatusCode);
}
