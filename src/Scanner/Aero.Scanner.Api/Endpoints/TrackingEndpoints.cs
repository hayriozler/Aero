using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>
/// What happened to a bag, and the location codes nobody has mapped yet. A handling company sees the events of the flights it
/// handles now; an event without a flight, or of a flight without a handler, is for the airport operator alone.
/// </summary>
public static class TrackingEndpoints
{
    // Tag numbers are used again, so a journey asked without dates is the latest one.
    private const int _defaultDays = 30;
    private const int _maxLocations = 500;

    public static IEndpointRouteBuilder MapTrackingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tracking")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        group.MapGet("/bags/{tag}/journey", GetJourney)
            .WithName("GetBagJourney")
            .Produces<BagJourneyDto>()
            .ProducesProblem(400)
            .ProducesProblem(404);

        group.MapGet("/unmapped-locations", GetUnmappedLocations)
            .WithName("GetUnmappedLocations")
            .Produces<IReadOnlyList<UnmappedLocationDto>>();

        return app;
    }

    private static async Task<Results<Ok<BagJourneyDto>, BadRequest<string>, NotFound>> GetJourney(
        string tag, IScannerDbContext db, HttpContext http, DateOnly? from = null, DateOnly? to = null, string? airline = null,
        CancellationToken ct = default)
    {
        if (tag.Length != 10 || !tag.All(char.IsAsciiDigit))
            return TypedResults.BadRequest("A tag number is 10 digits.");
        if (from > to)
            return TypedResults.BadRequest("'from' is after 'to'.");

        var query = Visible(db, http.GetCompanyScope()).AsNoTracking().Where(e => e.TagNumber == tag);
        if (!string.IsNullOrWhiteSpace(airline))
        {
            var code = airline.Trim().ToUpperInvariant();
            query = query.Where(e => e.AirlineCode == code);
        }

        // A tag has few events, so the dates are applied here.
        var events = await query.ToListAsync(ct);
        if (from is null && to is null && events.Count > 0)
            from = events.Max(DateOf).AddDays(-_defaultDays);
        events = events
            .Where(e => (from is null || DateOf(e) >= from) && (to is null || DateOf(e) <= to))
            .OrderBy(e => e.OccurredAtUtc).ThenBy(e => e.RecordedAtUtc).ThenBy(e => e.Id)
            .ToList();
        if (events.Count == 0)
            return TypedResults.NotFound();

        var journey = await ResolveAsync(db, events, ct);
        var summary = new BagJourneySummaryDto(
            await AcceptanceAsync(db, journey, ct),
            // Only a loaded event is a load: a site says with its points and its container setting what counts as one.
            First(journey, j => j.Effective == TrackingEventType.LoadedOnAircraft),
            First(journey, j => j.Effective is TrackingEventType.TransferDelivered or TrackingEventType.TransferAcquired
                || IsAt(j, TrackingStage.Transfer)),
            First(journey, j => j.Effective is TrackingEventType.DeliveredToArrivals or TrackingEventType.HandedToPassenger
                || IsAt(j, TrackingStage.Arrival)));

        return TypedResults.Ok(new BagJourneyDto(tag, from, to, summary, [.. journey.Select(ToDto)]));
    }

    private static async Task<Ok<IReadOnlyList<UnmappedLocationDto>>> GetUnmappedLocations(
        IScannerDbContext db, HttpContext http, CancellationToken ct)
    {
        var rows = await Visible(db, http.GetCompanyScope())
            .Where(e => e.TrackingPointId == null && e.RawLocation != null
                && !db.TrackingPointAliasSet.Any(a => a.Code == e.RawLocation.ToUpper()))
            .GroupBy(e => e.RawLocation!.ToUpper())
            .Select(g => new { Location = g.Key, Events = g.Count(), First = g.Min(e => e.OccurredAtUtc), Last = g.Max(e => e.OccurredAtUtc) })
            .OrderByDescending(x => x.Events).ThenBy(x => x.Location)
            .Take(_maxLocations)
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<UnmappedLocationDto>>(
            [.. rows.Select(x => new UnmappedLocationDto(x.Location, x.Events, x.First, x.Last))]);
    }

    private static IQueryable<BagTrackingEvent> Visible(IScannerDbContext db, CompanyScope scope)
    {
        if (scope.IsAirportOperator)
            return db.BagTrackingEventSet;
        var departures = db.DepartureFlightSet.OwnedBy(scope);
        var arrivals = db.ArrivalFlightSet.OwnedBy(scope);
        return db.BagTrackingEventSet.Where(e =>
            departures.Any(f => f.Id == e.DepartureFlightId) || arrivals.Any(f => f.Id == e.ArrivalFlightId));
    }

    private static DateOnly DateOf(BagTrackingEvent e) => e.FlightDate ?? DateOnly.FromDateTime(e.OccurredAtUtc);

    private sealed record JourneyEvent(BagTrackingEvent Event, TrackingPoint? Point, TrackingEventType Effective);

    // The point of an event recorded without one is found now, so that a location code mapped later places old events too.
    private static async Task<List<JourneyEvent>> ResolveAsync(IScannerDbContext db, List<BagTrackingEvent> events, CancellationToken ct)
    {
        var codes = events.Where(e => e.TrackingPointId == null && e.RawLocation != null)
            .Select(e => e.RawLocation!.ToUpperInvariant()).Distinct().ToList();
        var aliases = codes.Count == 0
            ? []
            : await db.TrackingPointAliasSet.AsNoTracking().Where(a => codes.Contains(a.Code))
                .ToDictionaryAsync(a => a.Code, a => a.TrackingPointId, StringComparer.OrdinalIgnoreCase, ct);
        var ids = events.Where(e => e.TrackingPointId != null).Select(e => e.TrackingPointId!.Value).Concat(aliases.Values).Distinct().ToList();
        var points = await db.TrackingPointSet.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var containerLoads = await BpmEventMapper.ContainerLoadsAsync(db, ct);

        return [.. events.Select(e =>
        {
            var later = e.TrackingPointId is null && e.RawLocation is { } raw && aliases.TryGetValue(raw, out var id) ? id : (int?)null;
            var point = (e.TrackingPointId ?? later) is { } pointId ? points.GetValueOrDefault(pointId) : null;
            // Only what a BPM's location decides can change; a status code says what happened wherever it was read.
            var effective = later is not null && point is not null && e.Source == TrackingSource.Bpm && !BpmEventMapper.IsStatusCode(e.ResultCode)
                ? BpmEventMapper.EventTypeOf(null, point, e.Direction, e.ContainerCode != null, e.Compartment != null, containerLoads)
                : e.EventType;
            return new JourneyEvent(e, point, effective);
        })];
    }

    // The point stands for this stage, and the event does not say the bag was missing or only announced.
    private static bool IsAt(JourneyEvent j, TrackingStage stage) =>
        j.Point?.Stage753 == stage && j.Effective is not (TrackingEventType.NotLoaded or TrackingEventType.Offloaded
            or TrackingEventType.NotSeen or TrackingEventType.Voided);

    // A scan is preferred; without one, the BSM of a bag checked in here shows that the airline has taken it.
    private static async Task<BagJourneyEvidenceDto?> AcceptanceAsync(IScannerDbContext db, List<JourneyEvent> journey, CancellationToken ct)
    {
        if (First(journey, j => j.Effective == TrackingEventType.Accepted || IsAt(j, TrackingStage.Acceptance)) is { } scanned)
            return scanned;

        var ids = journey.Where(j => j.Event.DepartureBagId != null).Select(j => j.Event.DepartureBagId!.Value).Distinct().ToList();
        var local = ids.Count == 0
            ? []
            : await db.DepartureBagSet.AsNoTracking().Where(b => ids.Contains(b.Id) && b.SourceIndicator == 'L')
                .Select(b => b.Id).ToListAsync(ct);
        return First(journey,
            j => j.Effective == TrackingEventType.BsmReceived && j.Event.DepartureBagId is { } bag && local.Contains(bag), "Message");
    }

    private static BagJourneyEvidenceDto? First(List<JourneyEvent> journey, Func<JourneyEvent, bool> match, string basis = "Tracking") =>
        journey.FirstOrDefault(match) is { } j
            ? new BagJourneyEvidenceDto(j.Event.EventUid, j.Effective.ToString(), j.Event.OccurredAtUtc, j.Event.TimeQuality.ToString(),
                j.Event.Source.ToString(), basis, j.Point?.Code)
            : null;

    private static BagJourneyEventDto ToDto(JourneyEvent j)
    {
        var e = j.Event;
        return new(e.EventUid, e.OccurredAtUtc, e.RecordedAtUtc, e.TimeQuality.ToString(), e.Source.ToString(), e.Origin.ToString(),
            e.EventType.ToString(), j.Effective.ToString(), e.Direction.ToString(), e.AirlineCode, e.FlightNumber, e.FlightDate,
            e.StationCode, e.HandlingCompanyCode, e.ResultCode, e.ReasonCode, e.RawLocation,
            j.Point is { } p ? new BagJourneyPointDto(p.Id, p.Code, p.Name, p.PointType.ToString(), p.Stage753.ToString()) : null,
            e.ContainerCode, e.Compartment, e.LoadSequence, e.HandheldTerminalId, e.UserName);
    }
}
