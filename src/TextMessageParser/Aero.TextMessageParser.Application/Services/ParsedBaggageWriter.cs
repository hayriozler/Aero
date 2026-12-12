using System.Text.Json;
using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Turns one parsed message into bag state: one <see cref="ParsedDepartureBaggage"/> per bag (created or updated), the
/// <see cref="ParsedPassenger"/> they belong to, and one <see cref="DepartureBaggageEvent"/> per bag as history.
/// Nothing is saved here. The processor saves everything with the text message status in one transaction, and the unique
/// indexes on the bag and the passenger are the final guard against a concurrent insert of the same row.
/// </summary>
/// <remarks>
/// Order: each bag remembers the message time and .V part number of the last message applied. An older message is only
/// written to the history (Applied = false), so an older BSM cannot overwrite a newer BSM CHG or BSM DEL.
/// </remarks>
public sealed class ParsedBaggageWriter(ITextMessageParserDbContext db)
{
    private readonly ParsedFlightWriter _flightWriter = new(db);
    private readonly ParsedArrivalBaggageWriter _arrivalWriter = new(db);

    public async Task ApplyAsync(TextMessage message, object result, CancellationToken cancellationToken)
    {
        switch (result)
        {
            case DepartureBagDto bagMessage:
                // A BPM has one entry per bag and flight, each with its own side; a BSM is one entry.
                foreach (var entry in bagMessage.Bags ?? [bagMessage])
                {
                    if (BagMessageRouting.SideOf(entry) == BagSide.Arrival)
                        await _arrivalWriter.ApplyAsync(message, entry, cancellationToken);
                    else
                        await ApplyDepartureAsync(message, entry, cancellationToken);
                }
                break;
            case BagRemovalDto arrivalRemoval when BagMessageRouting.SideOf(arrivalRemoval) == BagSide.Arrival:
                await _arrivalWriter.ApplyAsync(message, arrivalRemoval, cancellationToken);
                break;
            case BagRemovalDto removal:
                await ApplyRemovalAsync(message, removal, cancellationToken);
                break;
            case BcmDto bcm:
                // The BCM stays in the bag feed (GET /api/parsedmessages) as before; the flight state and its own event feed are new.
                await _flightWriter.ApplyAsync(message, bcm, cancellationToken);
                db.DepartureBaggageEvents.Add(DepartureBaggageEvent.Create(message.Id, message.Header.RoutingKey, null, null,
                    message.ReceivedAtUtc, ParsePart(bcm.PartNumber), true, bcm.AckRequest, bcm.SourceIndicator,
                    bcm.SourceAirportCode, bcm.AirlineCode, bcm.FlightNumber, bcm.FlightIataDate,
                    FlightDateResolver.Resolve(bcm.FlightIataDate, message.ReceivedAtUtc), null, new BaggageEventData()));
                break;
        }
    }

    // BSM, BSM CHG and BPM: create or update the bag, link the passenger, add BPM processing data.
    private async Task ApplyDepartureAsync(TextMessage message, DepartureBagDto d, CancellationToken cancellationToken)
    {
        var type = message.Header.RoutingKey;
        var at = message.ReceivedAtUtc;
        var part = ParsePart(d.PartNumber);
        var data = BuildData(d) with { Tag = type == Consts.BPM ? EventTagData.Of(d) : null };
        var tags = BagMessageRouting.TagsOf(d);
        var day = FlightDateResolver.Resolve(d.FlightIataDate, at);

        if (tags.Count == 0)
        {
            // A container move (.U only) names no bag. Keep it as history.
            db.DepartureBaggageEvents.Add(NewEvent(message, type, null, null, true, part, d.AckRequest, d.SourceIndicator, d.SourceAirportCode,
                d.AirlineCode, d.FlightNumber, d.FlightIataDate, day, d.Destination, data));
            return;
        }

        ParsedPassenger? passenger = null;
        foreach (var tag in tags)
        {
            var (bag, isNew) = await FindOrCreateAsync(tag, d.AirlineCode, d.FlightNumber, d.FlightIataDate, day, message, part, cancellationToken);
            var applied = isNew || bag.IsNewerOrSame(at, part, message.Id);
            if (applied)
            {
                bag.ApplyDeparture(d.AirlineCode, d.FlightNumber, d.FlightIataDate, day, d.Destination, d.SourceIndicator,
                    d.SourceAirportCode);
                // A BPM records data only: what the bag may do stays as the BSM stated it.
                if (type != Consts.BPM)
                    bag.ApplyAuthority(d.AuthorityToLoad, d.AuthorityToTransport, d.BagTagStatus);
                if (d.BaggageWeight is { } w)
                    bag.ApplyWeight(w.PiecesWeightIndicator, w.NumberOfCheckedBag, w.CheckedWeight, w.UncheckedWeight, w.Unit,
                        w.LengthOfBag, w.WidthOfBag, w.HeightOfBag, w.BaggageTypeCode);
                if (d.Onwards.Count > 0)
                    bag.ReplaceOnwards(d.Onwards.Select(o => ParsedDepartureBaggageOnward.Create(o.AirlineCode, o.FlightNumber, o.FlightIataDate,
                        FlightDateResolver.Resolve(o.FlightIataDate, at), o.Destination, o.Class)));
                // A BPM only adds processing data. A BSM or BSM CHG states the bag is on the flight (again).
                if (type != Consts.BPM)
                    bag.SetStatus(BaggageStatus.Active, at);
                if (data.Processing is not null)
                    bag.SetProcessingData(JsonSerializer.Serialize(data.Processing, BaggageEventData.JsonOptions));
                if (!string.IsNullOrWhiteSpace(d.PassengerName))
                {
                    passenger ??= await UpsertPassengerAsync(d, day, cancellationToken);
                    bag.LinkPassenger(passenger);
                }
                bag.Stamp(at, part, message.Id);
            }
            db.DepartureBaggageEvents.Add(NewEvent(message, type, tag, bag, applied, part, d.AckRequest, d.SourceIndicator, d.SourceAirportCode,
                d.AirlineCode, d.FlightNumber, d.FlightIataDate, day, d.Destination, data));
        }
    }

    // BSM DEL marks the bag deleted, BUM marks it unloaded. A bag that is not known yet is created in that state, so a
    // later (older) BSM cannot bring it back.
    private async Task ApplyRemovalAsync(TextMessage message, BagRemovalDto r, CancellationToken cancellationToken)
    {
        var type = message.Header.RoutingKey;
        var status = type == Consts.BUM ? BaggageStatus.Unloaded : BaggageStatus.Deleted;
        var at = message.ReceivedAtUtc;
        var part = ParsePart(r.PartNumber);
        var day = FlightDateResolver.Resolve(r.FlightIataDate, at);

        foreach (var tag in r.BagTags.Distinct())
        {
            var (bag, isNew) = await FindOrCreateAsync(tag, r.AirlineCode, r.FlightNumber, r.FlightIataDate, day, message, part, cancellationToken);
            var applied = isNew || bag.IsNewerOrSame(at, part, message.Id);
            if (applied)
            {
                bag.ApplySource(r.Destination, r.SourceIndicator, r.SourceAirportCode);
                bag.SetStatus(status, at);
                bag.Stamp(at, part, message.Id);
            }
            db.DepartureBaggageEvents.Add(NewEvent(message, type, tag, bag, applied, part, r.AckRequest, r.SourceIndicator, r.SourceAirportCode,
                r.AirlineCode, r.FlightNumber, r.FlightIataDate, day, r.Destination, new BaggageEventData()));
        }
    }

    private DepartureBaggageEvent NewEvent(TextMessage message, string type, string? tag, ParsedDepartureBaggage? bag, bool applied, int part,
        char? ackRequest, char? sourceIndicator, string sourceAirport, string airline, string flight, string date,
        DateOnly? day, string? destination, BaggageEventData data) =>
        DepartureBaggageEvent.Create(message.Id, type, tag, bag, message.ReceivedAtUtc, part, applied, ackRequest, sourceIndicator,
            sourceAirport, airline, flight, date, day, destination, data);

    private async Task<(ParsedDepartureBaggage Bag, bool IsNew)> FindOrCreateAsync(string tag, string airline, string flight, string date,
        DateOnly? day, TextMessage message, int part, CancellationToken cancellationToken)
    {
        var flightKnown = !string.IsNullOrEmpty(airline) && !string.IsNullOrEmpty(flight);
        bool Matches(ParsedDepartureBaggage b) => b.TagNumber == tag && (!flightKnown ||
            (b.AirlineCode == airline && b.FlightNumber == flight && b.FlightDay == day && b.FlightDate == date));

        var bag = db.ParsedDepartureBaggages.Local.FirstOrDefault(Matches);
        if (bag is null)
        {
            var query = db.ParsedDepartureBaggages.Include(b => b.Onwards).Where(b => b.TagNumber == tag);
            if (flightKnown)
                query = query.Where(b => b.AirlineCode == airline && b.FlightNumber == flight && b.FlightDay == day && b.FlightDate == date);
            // A message without a flight (a BPM with only .B) belongs to the bag that was touched last.
            bag = await query.OrderByDescending(b => b.UpdatedAtUtc).FirstOrDefaultAsync(cancellationToken);
        }
        if (bag is not null)
            return (bag, false);

        bag = ParsedDepartureBaggage.Create(tag, airline, flight, date, day, message.Id, message.ReceivedAtUtc, part);
        db.ParsedDepartureBaggages.Add(bag);
        return (bag, true);
    }

    private async Task<ParsedPassenger> UpsertPassengerAsync(DepartureBagDto d, DateOnly? day, CancellationToken cancellationToken)
        => await PassengerUpsert.UpsertAsync(db, d.PnrAddress, d.PassengerName, d.AirlineCode, d.FlightNumber, d.FlightIataDate, day,
            d.PassengerStatus == default ? null : d.PassengerStatus, d.PassengerSequenceNumber, d.PassengerSecurityNumber, d.PassengerClass,
            d.PassengerProfileStatus, d.SeatNumber, cancellationToken);

    private static BaggageEventData BuildData(DepartureBagDto d)
    {
        var hasProcessing = d.ProcessingInfo is not null || d.LoadUnits is { Count: > 0 } || d.Irregularities is { Count: > 0 }
            || d.LoadSequenceNumbers is { Count: > 0 };
        return new BaggageEventData
        {
            AuthorityToLoad = d.AuthorityToLoad,
            AuthorityToTransport = d.AuthorityToTransport,
            BagTagStatus = d.BagTagStatus,
            PnrAddress = d.PnrAddress,
            Onwards = [.. d.Onwards.Select(o => new EventOnward(o.AirlineCode, o.FlightNumber, o.FlightIataDate, o.Destination, o.Class))],
            Inbounds = d.Inbounds is { Count: > 0 } ? [.. d.Inbounds.Select(i => new EventInbound(i.AirlineCode, i.FlightNumber, i.FlightIataDate, i.Origin, i.Class))] : null,
            Passenger = string.IsNullOrWhiteSpace(d.PassengerName) && d.PassengerStatus == default
                ? null
                : new EventPassenger(d.PassengerStatus == default ? null : d.PassengerStatus, NullIfEmpty(d.PassengerName),
                    NullIfEmpty(d.PassengerSequenceNumber), NullIfEmpty(d.PassengerSecurityNumber), d.PassengerClass,
                    d.PassengerProfileStatus, NullIfEmpty(d.SeatNumber)),
            Weight = d.BaggageWeight is { } w
                ? new EventWeight(w.PiecesWeightIndicator, w.NumberOfCheckedBag, w.CheckedWeight, w.UncheckedWeight, w.Unit,
                    w.LengthOfBag, w.WidthOfBag, w.HeightOfBag, w.BaggageTypeCode)
                : null,
            Processing = !hasProcessing
                ? null
                : new EventProcessing(
                    d.ProcessingInfo is { } j
                        ? new EventProcessingInfo(j.SecondaryCode, j.AgentId, j.ScannerId, j.Date, j.Time, j.ReadLocation, j.SendLocation)
                        : null,
                    [.. (d.LoadUnits ?? []).Select(u => new EventLoadUnit(u.StowageDeviceId, u.Compartment, u.BagType, u.Class,
                        u.Destination, u.Sealed, u.ConnectionAirline, u.ConnectionFlight, u.ConnectionDate, u.ConnectionDestination))],
                    [.. (d.Irregularities ?? []).Select(b => new EventIrregularity(b.StatusCode, b.TagNumber, b.ConsecutiveTags))],
                    [.. d.LoadSequenceNumbers ?? []])
        };
    }

    private static int ParsePart(string? partNumber) => int.TryParse(partNumber, out var part) ? part : 0;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
