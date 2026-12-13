using Microsoft.Extensions.Logging;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>Finds the BRS departure flight a bag event is about, and the bag and passenger on it. Shared by the departure bag handlers.</summary>
public abstract class DepartureBagHandler(BrsOperations ops, string messageType) : IParserEventHandler<ParsedMessageResponse>
{
    protected BrsOperations Ops { get; } = ops;
    public string MessageType { get; } = messageType;

    public async Task<ApplyOutcome> HandleAsync(ParsedMessageResponse e, CancellationToken ct)
    {
        if (e.BagTags.Count == 0 || e.AirlineCode.Length == 0 || e.FlightNumber.Length == 0 || e.FlightDate.Length == 0)
            return ApplyOutcome.Skipped;

        var flight = await Ops.Db.DepartureFlightSet
            .Departing(e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate)
            .FirstOrDefaultAsync(ct);
        return flight is null ? ApplyOutcome.Deferred : await ApplyAsync(e, flight, ct);
    }

    protected abstract Task<ApplyOutcome> ApplyAsync(ParsedMessageResponse e, DepartureFlight flight, CancellationToken ct);

    // The bag of this tag on this flight: through its passenger, which belongs to the flight.
    protected Task<DepartureBag?> FindBagAsync(string tag, int flightId, CancellationToken ct) =>
        Ops.Db.DepartureBagSet.FirstOrDefaultAsync(b => b.TagNumber == tag && b.FlightPassenger.FlightId == flightId, ct);

    // What the message said about the bag. The message time is when the parser received it, not when it is applied here.
    protected Task RecordAsync(ParsedMessageResponse e, DepartureBag bag, DepartureFlight flight, TrackingSource source,
        TrackingEventType eventType, CancellationToken ct) =>
        Ops.Tracking.RecordAsync(TrackingFact.Of(bag, flight, source, eventType) with
        {
            TextMessageId = e.TextMessageId,
            OccurredAtUtc = e.CreatedAtUtc
        }, ct);

    protected static IEnumerable<string> TagsOf(ParsedMessageResponse e) => e.BagTags.Select(t => BrsOperations.Trim(t, BrsOperations.TagLength)!).Distinct();
}

/// <summary>BSM (new bag, departure or transfer side) and BSM CHG (change): creates or updates the bag and its passenger on the departure flight.</summary>
public abstract class DepartureBsmHandler(BrsOperations ops, string messageType, TrackingEventType eventType) : DepartureBagHandler(ops, messageType)
{
    protected override async Task<ApplyOutcome> ApplyAsync(ParsedMessageResponse e, DepartureFlight flight, CancellationToken ct)
    {
        if (e.Passenger is not { Name: { Length: > 0 } name } p)
        {
            Ops.Logger.LogWarning("{Type} for bag {Tag} on {Airline}{Flight} has no passenger name; the BRS cannot store a bag without a passenger.",
                MessageType, e.BagTags[0], e.AirlineCode, e.FlightNumber);
            return ApplyOutcome.Skipped;
        }

        var db = Ops.Db;
        var destination = BrsOperations.Trim(e.Onwards.Count > 0 ? e.Onwards[^1].Destination : e.Destination ?? flight.DestinationAirport, 3) ?? string.Empty;
        var isOnward = e.Onwards.Count > 0;
        var security = BrsOperations.Trim(p.SecurityNumber, 5);
        var sequence = BrsOperations.Trim(p.SequenceNumber, 5);
        var passenger = await FindPassengerAsync(flight.Id, name, security, sequence, ct);
        if (passenger is null)
        {
            passenger = DepartureFlightPassenger.Create(flight.Id, BrsOperations.Trim(name, 55)!, security, sequence, destination, isOnward, BrsOperations.Trim(p.SeatNumber, 8));
            db.DepartureFlightPassengerSet.Add(passenger);
            await db.SaveChangesAsync(ct); // the bags need its id
        }
        else
            passenger.ApplyMessage(security, sequence, BrsOperations.Trim(p.SeatNumber, 8), destination, isOnward);

        var bagClass = await Ops.ClassOfAsync(e.AirlineCode, p.Class, ct);
        List<DepartureBag> bags = [];
        foreach (var tag in TagsOf(e))
        {
            var bag = await FindBagAsync(tag, flight.Id, ct);
            if (bag is null)
            {
                bag = DepartureBag.Create(passenger.Id, e.AckRequest, e.AuthorityToLoad ?? true, e.AuthorityToTransport ?? true,
                    e.SourceIndicator ?? 'L', e.SourceAirport, tag, destination, isOnward, bagClass);
                db.DepartureBagSet.Add(bag);
            }
            else
                bag.ApplyBaggageMessage(e.AckRequest, e.AuthorityToLoad ?? bag.AuthorityToLoad, e.AuthorityToTransport ?? bag.AuthorityToTransport,
                    e.SourceIndicator, e.SourceAirport, destination, isOnward, bagClass);
            bags.Add(bag);
        }

        await db.SaveChangesAsync(ct); // the events need the ids of the new bags
        foreach (var bag in bags)
        {
            await Ops.Tracking.LinkAsync(TrackingDirection.Departure, bag.TagNumber, flight.Id, bag.Id, ct);
            await RecordAsync(e, bag, flight, TrackingSource.Bsm, eventType, ct);
        }
        await db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }

    // Security number first, then sequence number (each unique within the flight), then the name.
    private async Task<DepartureFlightPassenger?> FindPassengerAsync(int flightId, string name, string? security, string? sequence, CancellationToken ct)
    {
        var passengers = Ops.Db.DepartureFlightPassengerSet.Where(p => p.FlightId == flightId);
        DepartureFlightPassenger? found = null;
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

/// <summary>BSM: a new bag on a departure flight.</summary>
public sealed class BsmHandler(BrsOperations ops) : DepartureBsmHandler(ops, "BSM", TrackingEventType.BsmReceived);

/// <summary>BSM CHG: a change to a bag on a departure flight.</summary>
public sealed class BsmChgHandler(BrsOperations ops) : DepartureBsmHandler(ops, "BSMCHG", TrackingEventType.BsmChanged);

/// <summary>BSM DEL: the bag is deleted on the departure flight. A bag the BRS does not know yet defers the event.</summary>
public sealed class BsmDelHandler(BrsOperations ops) : DepartureBagHandler(ops, "BSMDEL")
{
    protected override async Task<ApplyOutcome> ApplyAsync(ParsedMessageResponse e, DepartureFlight flight, CancellationToken ct)
    {
        var any = false;
        foreach (var tag in TagsOf(e))
        {
            var bag = await FindBagAsync(tag, flight.Id, ct);
            if (bag is null)
                continue;
            any = true;
            bag.ApplyDeleteMessage();
            await RecordAsync(e, bag, flight, TrackingSource.Bsm, TrackingEventType.BsmDeleted, ct);
        }

        if (!any)
            return ApplyOutcome.DeferredForBag;
        await Ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}

/// <summary>BUM: the bag is unloaded from the departure flight (only when it can still be unloaded).</summary>
public sealed class BumHandler(BrsOperations ops) : DepartureBagHandler(ops, "BUM")
{
    protected override async Task<ApplyOutcome> ApplyAsync(ParsedMessageResponse e, DepartureFlight flight, CancellationToken ct)
    {
        var any = false;
        foreach (var tag in TagsOf(e))
        {
            var bag = await FindBagAsync(tag, flight.Id, ct);
            if (bag is null)
                continue;
            any = true;
            if (bag.ApplyUnloadMessage())
                await RecordAsync(e, bag, flight, TrackingSource.Bum, TrackingEventType.UnloadRequested, ct);
        }

        if (!any)
            return ApplyOutcome.DeferredForBag;
        await Ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}
