using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Interfaces;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.Tracking;

/// <summary>
/// Something that happened to a bag, as the caller knows it. <see cref="TrackingRecorder"/> adds what the event keeps from the BRS
/// flight and from the tenant.
/// </summary>
public sealed record TrackingFact(TrackingSource Source, TrackingEventType EventType, string TagNumber, TrackingDirection Direction)
{
    /// <summary>The BRS flight the bag is on, of the same direction as <see cref="Direction"/>; null when it is not known.</summary>
    public IFlight? Flight { get; init; }
    public long? BagId { get; init; }
    /// <summary>The text message that reported it. It gives the fact its source key.</summary>
    public long? TextMessageId { get; init; }
    /// <summary>The source key of a fact that has its own id. Without it and without a message, every report is a new fact.</summary>
    public string? SourceKey { get; init; }
    /// <summary>Null: now, when the system learns of it.</summary>
    public DateTime? OccurredAtUtc { get; init; }
    public string? ResultCode { get; init; }
    public string? ReasonCode { get; init; }
    public int? HandheldTerminalId { get; init; }
    public string? UserName { get; init; }
    public TimeQuality TimeQuality { get; init; } = TimeQuality.ReceiptOnly;
    public int? TrackingPointId { get; init; }
    /// <summary>The location as sent.</summary>
    public string? RawLocation { get; init; }
    public string? ContainerCode { get; init; }
    public string? Compartment { get; init; }
    public string? LoadSequence { get; init; }

    public static TrackingFact Of(DepartureBag bag, DepartureFlight flight, TrackingSource source, TrackingEventType eventType) =>
        new(source, eventType, bag.TagNumber, TrackingDirection.Departure) { Flight = flight, BagId = bag.Id };

    public static TrackingFact Of(ArrivalBag bag, ArrivalFlight flight, TrackingSource source, TrackingEventType eventType) =>
        new(source, eventType, bag.TagNumber, TrackingDirection.Arrival) { Flight = flight, BagId = bag.Id };
}

/// <summary>
/// The only writer of tracking events (the history copy of the migrator aside). The flight, airline and handling company of an event
/// are those of the BRS flight as it is now, never those of a message, which may carry a codeshare number. It only adds to the
/// context: the caller saves, together with its own change.
/// </summary>
public sealed class TrackingRecorder(
    IScannerDbContext db, ITenantContext tenant, ITenantStore tenants, TimeProvider clock, ILogger<TrackingRecorder> logger)
{
    private string? _station;

    /// <summary>Adds the event. False when the fact (source and source key) is recorded already.</summary>
    public async Task<bool> RecordAsync(TrackingFact fact, CancellationToken ct)
    {
        var flightId = fact.Flight switch { DepartureFlight d => d.Id, ArrivalFlight a => a.Id, _ => (int?)null };
        var sourceKey = fact.SourceKey ?? (fact.TextMessageId is { } message
            ? BagTrackingEvent.MessageSourceKey(message, fact.TagNumber, fact.EventType, fact.Direction, flightId)
            : null);
        if (sourceKey is not null && await IsRecordedAsync(fact.Source, sourceKey, ct))
            return false;

        var now = clock.GetUtcNow().UtcDateTime;
        var departure = fact.Direction == TrackingDirection.Departure;
        var eventUid = Guid.CreateVersion7();
        db.BagTrackingEventSet.Add(new BagTrackingEvent
        {
            EventUid = eventUid,
            Source = fact.Source,
            SourceKey = sourceKey ?? eventUid.ToString("N"),
            Origin = EventOrigin.Live,
            TagNumber = fact.TagNumber,
            Direction = fact.Direction,
            DepartureBagId = departure ? fact.BagId : null,
            ArrivalBagId = departure ? null : fact.BagId,
            DepartureFlightId = departure ? flightId : null,
            ArrivalFlightId = departure ? null : flightId,
            AirlineCode = fact.Flight?.AirlineCode,
            // Events are never changed, so a number that may have been cut is left out, as the history copy does.
            FlightNumber = fact.Flight is { } flight && !FlightNumbers.MayBeCut(flight.AirlineCode, flight.FlightNumber)
                ? flight.FlightNumber
                : null,
            FlightDate = fact.Flight?.FlightLocalDate,
            HandlingCompanyCode = fact.Flight?.HandlingCompanyCode,
            StationCode = await StationAsync(ct),
            EventType = fact.EventType,
            ResultCode = fact.ResultCode,
            ReasonCode = fact.ReasonCode,
            OccurredAtUtc = fact.OccurredAtUtc is { } occurred ? DateTime.SpecifyKind(occurred, DateTimeKind.Utc) : now,
            RecordedAtUtc = now,
            TimeQuality = fact.TimeQuality,
            TrackingPointId = fact.TrackingPointId,
            RawLocation = fact.RawLocation,
            ContainerCode = fact.ContainerCode,
            Compartment = fact.Compartment,
            LoadSequence = fact.LoadSequence,
            HandheldTerminalId = fact.HandheldTerminalId,
            UserName = fact.UserName,
            TextMessageId = fact.TextMessageId
        });
        return true;
    }

    /// <summary>
    /// Gives the events of this tag on this flight that have no bag yet the bag that is now known: the one change an event gets. It
    /// is written at once, inside the caller's transaction when there is one, so the bag must be saved.
    /// </summary>
    public Task<int> LinkAsync(TrackingDirection direction, string tagNumber, int flightId, long bagId, CancellationToken ct)
    {
        var events = db.BagTrackingEventSet.Where(e => e.TagNumber == tagNumber);
        return direction == TrackingDirection.Departure
            ? events.Where(e => e.DepartureFlightId == flightId && e.DepartureBagId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.DepartureBagId, bagId), ct)
            : events.Where(e => e.ArrivalFlightId == flightId && e.ArrivalBagId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ArrivalBagId, bagId), ct);
    }

    // Added and not saved yet, or in the database.
    private async Task<bool> IsRecordedAsync(TrackingSource source, string sourceKey, CancellationToken ct) =>
        db.BagTrackingEventSet.Local.Any(e => e.Source == source && e.SourceKey == sourceKey)
        || await db.BagTrackingEventSet.AnyAsync(e => e.Source == source && e.SourceKey == sourceKey, ct);

    // The home airport of the tenant. A scan or a message is not refused for a missing one.
    private async Task<string> StationAsync(CancellationToken ct)
    {
        if (_station is not null)
            return _station;
        var station = (await tenants.FindAsync(tenant.TenantId, ct))?.HomeAirport.Trim().ToUpperInvariant();
        if (station is not { Length: 3 })
        {
            logger.LogWarning("Tenant {TenantId}: the home airport '{Station}' is not an airport code; tracking events are recorded without a station.",
                tenant.TenantId, station);
            station = string.Empty;
        }
        return _station = station;
    }
}
