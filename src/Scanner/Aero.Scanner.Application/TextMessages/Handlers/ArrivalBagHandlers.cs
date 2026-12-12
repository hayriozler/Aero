using Microsoft.Extensions.Logging;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// Arrival (inbound-only) bag events from the parser's arrival feed. The BRS arrival flight comes from the flight system, so the bag is
/// attached to an existing <see cref="ArrivalFlight"/> that matches the inbound airline, number and date
/// (<see cref="FlightMatching.ArrivingAsync"/>). No arrival flight is ever created here: an event whose flight is not in the BRS yet is
/// deferred and offered again.
/// </summary>
public abstract class ArrivalBagHandler(BrsOperations ops, string messageType) : IParserEventHandler<ArrivalBaggageEventResponse>
{
    protected BrsOperations Ops { get; } = ops;
    public string MessageType { get; } = messageType;

    public async Task<ApplyOutcome> HandleAsync(ArrivalBaggageEventResponse e, CancellationToken ct)
    {
        if (e.TagNumber.Length == 0 || e.AirlineCode.Length == 0 || e.FlightNumber.Length == 0 || e.FlightDate.Length == 0)
            return ApplyOutcome.Skipped;

        var flights = await Ops.Db.ArrivalFlightSet.ArrivingAsync(e, ct);
        return flights.Count == 0 ? ApplyOutcome.Deferred : await ApplyAsync(e, flights, ct);
    }

    // The flights the event can be about, the best match first; never empty.
    protected abstract Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, IReadOnlyList<ArrivalFlight> flights, CancellationToken ct);

    protected Task<ArrivalBag?> FindBagAsync(string tag, int flightId, CancellationToken ct) =>
        Ops.Db.ArrivalBagSet.FirstOrDefaultAsync(b => b.TagNumber == tag && b.FlightPassenger.FlightId == flightId, ct);
}

/// <summary>BSM (terminating bag) and BSM CHG: creates or updates the arrival bag and its passenger on the arrival flight; a CHG or a newer BSM brings a deleted bag back.</summary>
public abstract class ArrivalBsmHandler(BrsOperations ops, string messageType, string eventId) : ArrivalBagHandler(ops, messageType)
{
    protected override async Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, IReadOnlyList<ArrivalFlight> flights, CancellationToken ct)
    {
        var flight = flights[0];
        if (e.Passenger is not { Name: { Length: > 0 } name } p)
        {
            Ops.Logger.LogWarning("Arrival {Type} for bag {Tag} on {Airline}{Flight} has no passenger name; the BRS cannot store a bag without a passenger.",
                MessageType, e.TagNumber, e.AirlineCode, e.FlightNumber);
            return ApplyOutcome.Skipped;
        }

        var db = Ops.Db;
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
        var tag = BrsOperations.Trim(e.TagNumber, BrsOperations.TagLength)!;
        var bag = await FindBagAsync(tag, flight.Id, ct);
        if (bag is null)
        {
            bag = ArrivalBag.Create(passenger.Id, e.SourceIndicator ?? 'X', e.ArrivalAirport, tag, bagClass);
            db.ArrivalBagSet.Add(bag);
        }
        else
            bag.ApplyBaggageMessage(e.SourceIndicator, e.ArrivalAirport, bagClass);
        await Ops.AddArrivalHistoryAsync(bag, e.TextMessageId, eventId, ct);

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
public sealed class ArrivalBsmMessageHandler(BrsOperations ops) : ArrivalBsmHandler(ops, "BSM", ArrivalBag.BsmEventId);

/// <summary>Arrival BSM CHG: a change to a terminating bag.</summary>
public sealed class ArrivalBsmChgHandler(BrsOperations ops) : ArrivalBsmHandler(ops, "BSMCHG", ArrivalBag.BsmChangeEventId);

/// <summary>Arrival BSM DEL: the terminating bag is no longer expected. A bag the BRS does not know yet defers the event.</summary>
public sealed class ArrivalBsmDelHandler(BrsOperations ops) : ArrivalBagHandler(ops, "BSMDEL")
{
    protected override async Task<ApplyOutcome> ApplyAsync(ArrivalBaggageEventResponse e, IReadOnlyList<ArrivalFlight> flights, CancellationToken ct)
    {
        // The bag may sit on a later match than the first: a nearer flight can have reached the BRS after the bag did.
        var tag = BrsOperations.Trim(e.TagNumber, BrsOperations.TagLength)!;
        ArrivalBag? bag = null;
        for (var i = 0; bag is null && i < flights.Count; i++)
            bag = await FindBagAsync(tag, flights[i].Id, ct);
        if (bag is null)
            return ApplyOutcome.Deferred;
        bag.ApplyDeleteMessage();
        await Ops.AddArrivalHistoryAsync(bag, e.TextMessageId, ArrivalBag.BsmDeleteEventId, ct);
        await Ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}
