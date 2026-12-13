using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Interfaces;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>What one BPM event says about one bag, whichever stream it came on.</summary>
internal sealed record BpmReading(long TextMessageId, DateTime ReceivedUtc, ParsedProcessingResponse? Processing, string TagNumber,
    TrackingDirection Direction);

internal static class BpmRecording
{
    /// <summary>
    /// Adds the one tracking event of a bag and flight. The source key holds the message, the tag and the flight but not the event
    /// type, so a message applied again adds nothing, also after a location code or a setting changed. The caller saves.
    /// </summary>
    public static async Task RecordAsync(BrsOperations ops, BpmReading bpm, IFlight? flight, long? bagId, CancellationToken ct)
    {
        var processing = bpm.Processing;
        var tag = processing?.Tag;
        var location = BrsOperations.Trim(processing?.ReadLocation, 100);
        var point = await PointAtAsync(ops, location, ct);
        var status = BrsOperations.Trim(tag?.StatusCode, 16)?.ToUpperInvariant();
        var type = BpmEventMapper.EventTypeOf(status, point, bpm.Direction, !string.IsNullOrWhiteSpace(tag?.LoadUnit),
            !string.IsNullOrWhiteSpace(tag?.Compartment), await BpmEventMapper.ContainerLoadsAsync(ops.Db, ct));
        var occurred = BpmEventMapper.ProcessedUtc(processing?.ProcessedDate, processing?.ProcessedTime, bpm.ReceivedUtc, ops.TimeZone);
        var screening = tag?.Screening?.LastOrDefault(s => !string.IsNullOrWhiteSpace(s.Result));
        // A bag that was not loaded or not seen was not in the unit the message names at that moment.
        var inUnit = status is not ("NAL" or "UNS");
        var flightId = flight switch { DepartureFlight d => d.Id, ArrivalFlight a => a.Id, _ => (int?)null };
        var side = bpm.Direction == TrackingDirection.Arrival ? 'A' : 'D';

        await ops.Tracking.RecordAsync(new TrackingFact(TrackingSource.Bpm, type, bpm.TagNumber, bpm.Direction)
        {
            Flight = flight,
            BagId = bagId,
            TextMessageId = bpm.TextMessageId,
            SourceKey = flightId is { } id ? $"{bpm.TextMessageId}:{bpm.TagNumber}:{side}{id}" : $"{bpm.TextMessageId}:{bpm.TagNumber}",
            OccurredAtUtc = occurred ?? bpm.ReceivedUtc,
            TimeQuality = occurred is null ? TimeQuality.ReceiptOnly : TimeQuality.Message,
            TrackingPointId = point?.Id,
            RawLocation = location,
            ResultCode = status ?? BrsOperations.Trim(screening?.Result, 16),
            ReasonCode = status is null ? BrsOperations.Trim(screening?.Reason, 64) : null,
            UserName = BrsOperations.Trim(processing?.AgentId, 20),
            ContainerCode = inUnit ? BrsOperations.Trim(tag?.LoadUnit, 20) : null,
            Compartment = inUnit ? BrsOperations.Trim(tag?.Compartment, 10) : null,
            LoadSequence = BrsOperations.Trim(tag?.LoadSequence, 10)
        }, ct);
    }

    // The configured meaning of a location code; a code nobody mapped is kept as sent and resolved when the journey is read.
    private static async Task<TrackingPoint?> PointAtAsync(BrsOperations ops, string? location, CancellationToken ct)
    {
        if (location is null)
            return null;
        var code = location.ToUpperInvariant();
        return await ops.Db.TrackingPointSet.AsNoTracking()
            .FirstOrDefaultAsync(p => ops.Db.TrackingPointAliasSet.Any(a => a.Code == code && a.TrackingPointId == p.Id), ct);
    }
}

/// <summary>
/// BPM on the departure and transfer stream: one tracking event per bag and flight. No bag changes. A bag the BRS does not know yet
/// is recorded at once and linked when its BSM arrives; a flight it does not have yet defers the event. A message without a flight
/// is recorded against the tag alone.
/// </summary>
public sealed class BpmHandler(BrsOperations ops) : IParserEventHandler<ParsedMessageResponse>, ITrackingOnlyHandler
{
    public string MessageType => "BPM";

    public async Task<ApplyOutcome> HandleAsync(ParsedMessageResponse e, CancellationToken ct)
    {
        // A container move names no bag, and a tracking event is about one.
        if (e.BagTags.Count == 0)
            return ApplyOutcome.Skipped;

        DepartureFlight? flight = null;
        if (e.AirlineCode.Length > 0 && e.FlightNumber.Length > 0 && e.FlightDate.Length > 0)
        {
            flight = await ops.Db.DepartureFlightSet
                .Departing(e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate)
                .FirstOrDefaultAsync(ct);
            if (flight is null)
                return ApplyOutcome.Deferred;
        }

        foreach (var tag in e.BagTags.Select(t => BrsOperations.Trim(t, BrsOperations.TagLength)!).Distinct())
        {
            var bagId = flight is null
                ? null
                : await ops.Db.DepartureBagSet.Where(b => b.TagNumber == tag && b.FlightPassenger.FlightId == flight.Id)
                    .Select(b => (long?)b.Id).FirstOrDefaultAsync(ct);
            await BpmRecording.RecordAsync(ops,
                new BpmReading(e.TextMessageId, e.EventTimeUtc ?? e.CreatedAtUtc, e.Processing, tag, TrackingDirection.Departure), flight, bagId, ct);
        }

        await ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}

/// <summary>BPM of a terminating bag: the same on the arrival side.</summary>
public sealed class ArrivalBpmHandler(BrsOperations ops) : ArrivalBagHandler(ops, "BPM"), ITrackingOnlyHandler
{
    protected override async Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, ArrivalMatch match, CancellationToken ct)
    {
        // Where the bag already is, as for a delete; else the arrival the message names.
        var tag = BrsOperations.Trim(e.TagNumber, BrsOperations.TagLength)!;
        var (bag, flight) = await FindBagAroundAsync(tag, match, ct);
        flight ??= match.Flights.Count > 0 ? match.Flights[0] : null;
        if (flight is null)
            return ApplyOutcome.Deferred;

        await BpmRecording.RecordAsync(Ops,
            new BpmReading(e.TextMessageId, e.EventTimeUtc, e.Processing, tag, TrackingDirection.Arrival), flight, bag?.Id, ct);
        await Ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}
