using Microsoft.Extensions.Logging;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// Arrival (inbound-only) bag events from the parser's arrival feed. The BRS arrival flight comes from the flight system, so the bag is
/// attached to an existing <see cref="ArrivalFlight"/> that matches the inbound airline, number and date
/// (<see cref="FlightMatching.ArrivingAsync"/>). When an <see cref="ArrivalDayOffset"/> is configured for the flight number, only the
/// arrival on that many days after the departure date is taken (<see cref="FlightMatching.DaysAfterDeparture"/>). No arrival flight is
/// ever created here: an event whose flight is not in the BRS yet is deferred and offered again.
/// </summary>
public abstract class ArrivalBagHandler(BrsOperations ops, string messageType) : IParserEventHandler<ArrivalBaggageEventResponse>
{
    protected BrsOperations Ops { get; } = ops;
    public string MessageType { get; } = messageType;

    public async Task<ApplyOutcome> HandleAsync(ArrivalBaggageEventResponse e, CancellationToken ct)
    {
        if (e.TagNumber.Length == 0 || e.AirlineCode.Length == 0 || e.FlightNumber.Length == 0 || e.FlightDate.Length == 0)
            return ApplyOutcome.Skipped;

        var number = FlightNumbers.Canonical(e.AirlineCode, e.FlightNumber);
        var offsets = await Ops.Db.ArrivalDayOffsetSet.Where(o => o.AirlineCode == e.AirlineCode).ToListAsync(ct);
        var days = offsets.FirstOrDefault(o => FlightNumbers.Canonical(o.AirlineCode, o.FlightNumber) == number)?.DaysAfterDeparture;
        var nearby = await Ops.Db.ArrivalFlightSet.ArrivingAsync(e, ct);
        var flights = days is { } configured ? nearby.DaysAfterDeparture(e.FlightDay, configured) : nearby;
        return await ApplyAsync(e, new ArrivalMatch(flights, nearby, days is not null), ct);
    }

    /// <summary>
    /// <see cref="Flights"/> is what the event is about, the best first, empty when that flight is not in the BRS. <see cref="Nearby"/> is
    /// every arrival of this number around the date: where a bag of an earlier message can be. Without a configured offset the two are equal.
    /// </summary>
    protected sealed record ArrivalMatch(IReadOnlyList<ArrivalFlight> Flights, IReadOnlyList<ArrivalFlight> Nearby, bool Configured);

    protected abstract Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, ArrivalMatch match, CancellationToken ct);

    // What the message said about the bag. The message time is when the parser received it, not when it is applied here.
    protected Task RecordAsync(ArrivalBaggageEventResponse e, ArrivalBag bag, ArrivalFlight flight, TrackingEventType eventType,
        CancellationToken ct) =>
        Ops.Tracking.RecordAsync(TrackingFact.Of(bag, flight, TrackingSource.Bsm, eventType) with
        {
            TextMessageId = e.TextMessageId,
            OccurredAtUtc = e.CreatedAtUtc
        }, ct);

    protected Task<ArrivalBag?> FindBagAsync(string tag, int flightId, CancellationToken ct) =>
        Ops.Db.ArrivalBagSet.FirstOrDefaultAsync(b => b.TagNumber == tag && b.FlightPassenger.FlightId == flightId, ct);
}

/// <summary>BSM (terminating bag) and BSM CHG: creates or updates the arrival bag and its passenger on the arrival flight; a CHG or a newer BSM brings a deleted bag back.</summary>
public abstract class ArrivalBsmHandler(BrsOperations ops, string messageType, TrackingEventType eventType) : ArrivalBagHandler(ops, messageType)
{
    protected override async Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, ArrivalMatch match, CancellationToken ct)
    {
        if (match.Flights.Count == 0)
            return ApplyOutcome.Deferred;
        var flight = match.Flights[0];
        if (e.Passenger is not { Name: { Length: > 0 } name } p)
        {
            Ops.Logger.LogWarning("Arrival {Type} for bag {Tag} on {Airline}{Flight} has no passenger name; the BRS cannot store a bag without a passenger.",
                MessageType, e.TagNumber, e.AirlineCode, e.FlightNumber);
            return ApplyOutcome.Skipped;
        }

        var db = Ops.Db;
        var tag = BrsOperations.Trim(e.TagNumber, BrsOperations.TagLength)!;
        // A bag can be on another day's arrival, put there before the offset was configured.
        List<ArrivalBag> elsewhere = [];
        if (match.Configured)
        {
            var others = match.Nearby.Where(f => f.Id != flight.Id).Select(f => f.Id).ToList();
            elsewhere = await db.ArrivalBagSet.Include(b => b.FlightPassenger)
                .Where(b => b.TagNumber == tag && !b.IsDeleted && others.Contains(b.FlightPassenger.FlightId))
                .ToListAsync(ct);
            // A bag that was already unloaded was on that flight, whatever the offset says: the message is applied there.
            if (elsewhere.FirstOrDefault(b => b.ArrivalBaggageStatus != ArrivalBaggageStatus.Waiting) is { } unloaded)
            {
                flight = match.Nearby.First(f => f.Id == unloaded.FlightPassenger.FlightId);
                elsewhere = [];
            }
        }

        var security = BrsOperations.Trim(p.SecurityNumber, 5);
        var sequence = BrsOperations.Trim(p.SequenceNumber, 5);
        var seat = BrsOperations.Trim(p.SeatNumber, 8);
        var passenger = await FindPassengerAsync(flight.Id, name, security, sequence, ct);
        if (passenger is null)
        {
            passenger = ArrivalFlightPassenger.Create(flight.Id, BrsOperations.Trim(name, 55)!, security, sequence,
                BrsOperations.Trim(e.ArrivalAirport, 3) ?? string.Empty, false, seat);
            db.ArrivalFlightPassengerSet.Add(passenger);
            await db.SaveChangesAsync(ct); // the bag needs its id
        }
        else
            passenger.ApplyMessage(security, sequence, seat);

        var bagClass = await Ops.ClassOfAsync(e.AirlineCode, p.Class ?? e.InboundClass, ct);
        var bag = await FindBagAsync(tag, flight.Id, ct);
        if (bag is null)
        {
            bag = ArrivalBag.Create(passenger.Id, e.SourceIndicator ?? 'X', e.ArrivalAirport, tag, bagClass);
            db.ArrivalBagSet.Add(bag);
        }
        else
            bag.ApplyBaggageMessage(e.SourceIndicator, e.ArrivalAirport, bagClass);

        // The expectation on the other day is withdrawn, so that the bag is not counted as missing there.
        foreach (var stale in elsewhere)
        {
            stale.ApplyDeleteMessage();
            var staleFlight = match.Nearby.First(f => f.Id == stale.FlightPassenger.FlightId);
            await RecordAsync(e, stale, staleFlight, TrackingEventType.BsmDeleted, ct);
            Ops.Logger.LogInformation("Arrival bag {Tag} of {Airline}{Flight} moved to the arrival of its configured day.", tag, e.AirlineCode, e.FlightNumber);
        }

        await db.SaveChangesAsync(ct); // the event needs the id of a new bag
        await Ops.Tracking.LinkAsync(TrackingDirection.Arrival, tag, flight.Id, bag.Id, ct);
        await RecordAsync(e, bag, flight, eventType, ct);
        await db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }

    private async Task<ArrivalFlightPassenger?> FindPassengerAsync(int flightId, string name, string? security, string? sequence, CancellationToken ct)
    {
        var passengers = Ops.Db.ArrivalFlightPassengerSet.Where(p => p.FlightId == flightId);
        ArrivalFlightPassenger? found = null;
        if (security is not null)
            found = await passengers.FirstOrDefaultAsync(p => p.SecurityNumber == security, ct);
        if (found is null && sequence is not null)
            found = await passengers.FirstOrDefaultAsync(p => p.SequenceNumber == sequence, ct);
        if (found is null)
        {
            var trimmed = BrsOperations.Trim(name, 55)!;
            found = await passengers.FirstOrDefaultAsync(p => p.PassengerName == trimmed, ct);
        }
        return found;
    }
}

/// <summary>Arrival BSM: a terminating bag.</summary>
public sealed class ArrivalBsmMessageHandler(BrsOperations ops) : ArrivalBsmHandler(ops, "BSM", TrackingEventType.BsmReceived);

/// <summary>Arrival BSM CHG: a change to a terminating bag.</summary>
public sealed class ArrivalBsmChgHandler(BrsOperations ops) : ArrivalBsmHandler(ops, "BSMCHG", TrackingEventType.BsmChanged);

/// <summary>Arrival BSM DEL: the terminating bag is no longer expected. A bag the BRS does not know yet defers the event.</summary>
public sealed class ArrivalBsmDelHandler(BrsOperations ops) : ArrivalBagHandler(ops, "BSMDEL")
{
    protected override async Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, ArrivalMatch match, CancellationToken ct)
    {
        // The bag may sit on another flight than the best match: a nearer flight can have reached the BRS after the bag did, or the
        // offset was configured after it. The tag names the bag, so it is removed wherever it is around that date.
        var tag = BrsOperations.Trim(e.TagNumber, BrsOperations.TagLength)!;
        var flights = match.Flights.Concat(match.Nearby.Except(match.Flights)).ToList();
        ArrivalBag? bag = null;
        ArrivalFlight? flight = null;
        for (var i = 0; i < flights.Count && bag is not { IsDeleted: false }; i++)
        {
            if (await FindBagAsync(tag, flights[i].Id, ct) is { } found && (bag is null || !found.IsDeleted))
                (bag, flight) = (found, flights[i]);
        }
        if (bag is null || flight is null)
            return match.Flights.Count == 0 ? ApplyOutcome.Deferred : ApplyOutcome.DeferredForBag;
        bag.ApplyDeleteMessage();
        await RecordAsync(e, bag, flight, TrackingEventType.BsmDeleted, ct);
        await Ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}
