using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Enums;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.TextMessages;

/// <summary>What happened to one event of the parser feed.</summary>
public enum ApplyOutcome
{
    /// <summary>It changed (or confirmed) the Scanner data.</summary>
    Applied,
    /// <summary>The Scanner has nothing to do with it (a message type it does not store, or data it cannot use). Acknowledge it.</summary>
    Skipped,
    /// <summary>The flight or bag it is about is not in the Scanner yet. Do not acknowledge it; it is offered again.</summary>
    Deferred
}

public interface IParsedMessageApplier
{
    /// <summary>Applies a BCM FOM / FCM to the departure flight (the baggage state). Saves.</summary>
    Task<ApplyOutcome> ApplyFlightEventAsync(FlightEventResponse flightEvent, CancellationToken ct);

    /// <summary>Applies a BSM, BSM CHG, BSM DEL or BUM to the departure bag, its passenger and the bag history. Saves.</summary>
    Task<ApplyOutcome> ApplyBagEventAsync(ParsedMessageResponse bagEvent, CancellationToken ct);
}

/// <summary>
/// Writes the events of the Text Message Parser into the BRS (Scanner) tables. Every method can be repeated for the same event
/// (the feed is at-least-once: an event is acknowledged after it was saved) and gives the same result: flights and bags are looked
/// up by their business key, the data is set rather than added, the baggage state ignores a message older than the one it holds,
/// and a history row is written once per bag, text message and event id.
/// </summary>
public sealed class ParsedMessageApplier(IScannerDbContext db, ILogger<ParsedMessageApplier> logger) : IParsedMessageApplier
{
    private const int _tagLength = 10;

    public async Task<ApplyOutcome> ApplyFlightEventAsync(FlightEventResponse flightEvent, CancellationToken ct)
    {
        string? state = flightEvent.MessageType.ToUpperInvariant() switch
        {
            "FOM" => "OPEN",
            "FCM" => "CLOSED",
            _ => null
        };
        if (state is null)
            return ApplyOutcome.Skipped;
        if (flightEvent.AirlineCode.Length == 0 || flightEvent.FlightNumber.Length == 0 || flightEvent.FlightDate.Length == 0)
            return ApplyOutcome.Skipped;

        var flights = await db.DepartureFlightSet
            .Where(f => f.AirlineCode == flightEvent.AirlineCode && f.FlightNumber == flightEvent.FlightNumber && f.FlightIataDate == flightEvent.FlightDate)
            .ToListAsync(ct);
        if (flights.Count == 0)
            return ApplyOutcome.Deferred;

        // The same number and date can be flown to more than one destination (multi-sector). When the parser named destinations,
        // pick the BRS flights that go to any of them (final or next airport); a single flight is applied as it is.
        var destinations = flightEvent.Destinations.Append(flightEvent.Destination).Where(d => !string.IsNullOrWhiteSpace(d)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (destinations.Count > 0 && flights.Count > 1)
        {
            flights = flights.Where(f => destinations.Contains(f.DestinationAirport) || destinations.Contains(f.NextAirport)).ToList();
            if (flights.Count == 0)
                return ApplyOutcome.Deferred;
        }

        foreach (var flight in flights)
            flight.SetBaggageState(state, flightEvent.EventTimeUtc);
        await db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }

    public async Task<ApplyOutcome> ApplyBagEventAsync(ParsedMessageResponse e, CancellationToken ct)
    {
        var type = e.MessageType.ToUpperInvariant();
        if (type is not ("BSM" or "BSMCHG" or "BSMDEL" or "BUM"))
            return ApplyOutcome.Skipped; // BPM processing data and BCM (the flight feed has those) are not stored in the BRS.
        if (e.BagTags.Count == 0 || e.AirlineCode.Length == 0 || e.FlightNumber.Length == 0 || e.FlightDate.Length == 0)
            return ApplyOutcome.Skipped;

        var flight = await db.DepartureFlightSet
            .FirstOrDefaultAsync(f => f.AirlineCode == e.AirlineCode && f.FlightNumber == e.FlightNumber && f.FlightIataDate == e.FlightDate, ct);
        if (flight is null)
            return ApplyOutcome.Deferred;

        return type is "BSM" or "BSMCHG"
            ? await ApplyBsmAsync(e, type, flight, ct)
            : await ApplyRemovalAsync(e, type, flight, ct);
    }

    private async Task<ApplyOutcome> ApplyBsmAsync(ParsedMessageResponse e, string type, DepartureFlight flight, CancellationToken ct)
    {
        if (e.Passenger is not { Name: { Length: > 0 } name } p)
        {
            logger.LogWarning("{Type} for bag {Tag} on {Airline}{Flight} has no passenger name; the BRS cannot store a bag without a passenger.",
                type, e.BagTags[0], e.AirlineCode, e.FlightNumber);
            return ApplyOutcome.Skipped;
        }

        var destination = Trim(e.Onwards.Count > 0 ? e.Onwards[^1].Destination : e.Destination ?? flight.DestinationAirport, 3) ?? string.Empty;
        var isOnward = e.Onwards.Count > 0;
        var security = Trim(p.SecurityNumber, 5);
        var sequence = Trim(p.SequenceNumber, 5);
        var passenger = await FindPassengerAsync(flight.Id, name, security, sequence, ct);
        if (passenger is null)
        {
            passenger = DepartureFlightPassenger.Create(flight.Id, Trim(name, 55)!, security, sequence, destination, isOnward, Trim(p.SeatNumber, 8));
            db.DepartureFlightPassengerSet.Add(passenger);
            await db.SaveChangesAsync(ct); // the bags need its id
        }
        else
            passenger.ApplyMessage(security, sequence, Trim(p.SeatNumber, 8), destination, isOnward);

        var bagClass = await ClassOfAsync(e.AirlineCode, p.Class, ct);
        var eventId = type == "BSM" ? DepartureBag.BsmEventId : DepartureBag.BsmChangeEventId;
        foreach (var tag in e.BagTags.Select(t => Trim(t, _tagLength)!).Distinct())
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
            await AddHistoryAsync(bag, e.TextMessageId, eventId, ct);
        }

        await db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }

    private async Task<ApplyOutcome> ApplyRemovalAsync(ParsedMessageResponse e, string type, DepartureFlight flight, CancellationToken ct)
    {
        var any = false;
        foreach (var tag in e.BagTags.Select(t => Trim(t, _tagLength)!).Distinct())
        {
            var bag = await FindBagAsync(tag, flight.Id, ct);
            if (bag is null)
                continue;
            any = true;
            if (type == "BSMDEL")
            {
                bag.ApplyDeleteMessage();
                await AddHistoryAsync(bag, e.TextMessageId, DepartureBag.BsmDeleteEventId, ct);
            }
            else if (bag.ApplyUnloadMessage())
                await AddHistoryAsync(bag, e.TextMessageId, DepartureBag.BumEventId, ct);
        }

        if (!any)
            return ApplyOutcome.Deferred;
        await db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }

    // The bag of this tag on this flight: through its passenger, which belongs to the flight.
    private Task<DepartureBag?> FindBagAsync(string tag, int flightId, CancellationToken ct) =>
        db.DepartureBagSet.FirstOrDefaultAsync(b => b.TagNumber == tag && b.FlightPassenger.FlightId == flightId, ct);

    // Security number first, then sequence number (each unique within the flight), then the name.
    private async Task<DepartureFlightPassenger?> FindPassengerAsync(int flightId, string name, string? security, string? sequence, CancellationToken ct)
    {
        var passengers = db.DepartureFlightPassengerSet.Where(p => p.FlightId == flightId);
        DepartureFlightPassenger? found = null;
        if (security is not null)
            found = await passengers.FirstOrDefaultAsync(p => p.SecurityNumber == security, ct);
        if (found is null && sequence is not null)
            found = await passengers.FirstOrDefaultAsync(p => p.SequenceNumber == sequence, ct);
        if (found is null)
        {
            var trimmed = Trim(name, 55)!;
            found = await passengers.FirstOrDefaultAsync(p => p.PassengerName == trimmed, ct);
        }
        return found;
    }

    private async Task AddHistoryAsync(DepartureBag bag, long textMessageId, string eventId, CancellationToken ct)
    {
        // A bag that is not saved yet has no history; for a saved bag the same message is written once.
        if (bag.Id != 0 && await db.DepartureBagEventSet.AnyAsync(h => h.BagId == bag.Id && h.MessageId == textMessageId && h.EventId == eventId, ct))
            return;
        db.DepartureBagEventSet.Add(DepartureBagEvent.Create(bag, textMessageId, eventId));
    }

    // The class of the passenger after the airline's class map; F is first, C and J are business, anything else economy.
    private async Task<BaggageClass> ClassOfAsync(string airline, char? sourceClass, CancellationToken ct)
    {
        if (sourceClass is not { } source)
            return BaggageClass.Economy;
        var mapped = await db.AirlineClassMapSet
            .Where(m => m.AirlineCode == airline && m.SourceClass == source)
            .Select(m => (char?)m.TargetClass)
            .FirstOrDefaultAsync(ct) ?? source;
        return char.ToUpperInvariant(mapped) switch
        {
            'F' => BaggageClass.First,
            'C' or 'J' => BaggageClass.Business,
            _ => BaggageClass.Economy
        };
    }

    private static string? Trim(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } t && t.Length > max ? t[..max] : value.Trim();
}
