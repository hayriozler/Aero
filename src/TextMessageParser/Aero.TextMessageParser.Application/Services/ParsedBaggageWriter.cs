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
    private const int _maxConsecutiveTags = 999;
    private readonly ParsedFlightWriter _flightWriter = new(db);

    public async Task ApplyAsync(TextMessage message, object result, CancellationToken cancellationToken)
    {
        switch (result)
        {
            case DepartureBagDto departure:
                await ApplyDepartureAsync(message, departure, cancellationToken);
                break;
            case BagRemovalDto removal:
                await ApplyRemovalAsync(message, removal, cancellationToken);
                break;
            case BcmDto bcm:
                // The BCM stays in the bag feed (GET /api/parsedmessages) as before; the flight state and its own event feed are new.
                await _flightWriter.ApplyAsync(message, bcm, cancellationToken);
                db.DepartureBaggageEvents.Add(DepartureBaggageEvent.Create(message.Id, message.Header.RoutingKey, null, null,
                    message.ReceivedAtUtc, ParsePart(bcm.PartNumber), true, bcm.AckRequest, bcm.SourceIndicator,
                    bcm.SourceAirportCode, bcm.AirlineCode, bcm.FlightNumber, bcm.FlightIataDate, null, new BaggageEventData()));
                break;
        }
    }

    // BSM, BSM CHG and BPM: create or update the bag, link the passenger, add BPM processing data.
    private async Task ApplyDepartureAsync(TextMessage message, DepartureBagDto d, CancellationToken cancellationToken)
    {
        var type = message.Header.RoutingKey;
        var at = message.ReceivedAtUtc;
        var part = ParsePart(d.PartNumber);
        var data = BuildData(d);
        var tags = TagsOf(d);

        if (tags.Count == 0)
        {
            // A container move (.U only) names no bag. Keep it as history.
            db.DepartureBaggageEvents.Add(NewEvent(message, type, null, null, true, part, d.AckRequest, d.SourceIndicator, d.SourceAirportCode,
                d.AirlineCode, d.FlightNumber, d.FlightIataDate, d.Destination, data));
            return;
        }

        ParsedPassenger? passenger = null;
        foreach (var tag in tags)
        {
            var (bag, isNew) = await FindOrCreateAsync(tag, d.AirlineCode, d.FlightNumber, d.FlightIataDate, message, part, cancellationToken);
            var applied = isNew || bag.IsNewerOrSame(at, part, message.Id);
            if (applied)
            {
                bag.ApplyDeparture(d.AirlineCode, d.FlightNumber, d.FlightIataDate, d.Destination, d.SourceIndicator,
                    d.SourceAirportCode, d.AuthorityToLoad, d.AuthorityToTransport, d.BagTagStatus);
                if (d.BaggageWeight is { } w)
                    bag.ApplyWeight(w.PiecesWeightIndicator, w.NumberOfCheckedBag, w.CheckedWeight, w.UncheckedWeight, w.Unit,
                        w.LengthOfBag, w.WidthOfBag, w.HeightOfBag, w.BaggageTypeCode);
                if (d.Onwards.Count > 0)
                    bag.ReplaceOnwards(d.Onwards.Select(o => ParsedDepartureBaggageOnward.Create(o.AirlineCode, o.FlightNumber, o.FlightIataDate, o.Destination, o.Class)));
                // A BPM only adds processing data. A BSM or BSM CHG states the bag is on the flight (again).
                if (type != Consts.BPM)
                    bag.SetStatus(BaggageStatus.Active, at);
                if (data.Processing is not null)
                    bag.SetProcessingData(JsonSerializer.Serialize(data.Processing, BaggageEventData.JsonOptions));
                if (!string.IsNullOrWhiteSpace(d.PassengerName))
                {
                    passenger ??= await UpsertPassengerAsync(d, cancellationToken);
                    bag.LinkPassenger(passenger);
                }
                bag.Stamp(at, part, message.Id);
            }
            db.DepartureBaggageEvents.Add(NewEvent(message, type, tag, bag, applied, part, d.AckRequest, d.SourceIndicator, d.SourceAirportCode,
                d.AirlineCode, d.FlightNumber, d.FlightIataDate, d.Destination, data));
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

        foreach (var tag in r.BagTags.Distinct())
        {
            var (bag, isNew) = await FindOrCreateAsync(tag, r.AirlineCode, r.FlightNumber, r.FlightIataDate, message, part, cancellationToken);
            var applied = isNew || bag.IsNewerOrSame(at, part, message.Id);
            if (applied)
            {
                bag.ApplySource(r.Destination, r.SourceIndicator, r.SourceAirportCode);
                bag.SetStatus(status, at);
                bag.Stamp(at, part, message.Id);
            }
            db.DepartureBaggageEvents.Add(NewEvent(message, type, tag, bag, applied, part, r.AckRequest, r.SourceIndicator, r.SourceAirportCode,
                r.AirlineCode, r.FlightNumber, r.FlightIataDate, r.Destination, new BaggageEventData()));
        }
    }

    private DepartureBaggageEvent NewEvent(TextMessage message, string type, string? tag, ParsedDepartureBaggage? bag, bool applied, int part,
        char? ackRequest, char? sourceIndicator, string sourceAirport, string airline, string flight, string date,
        string? destination, BaggageEventData data) =>
        DepartureBaggageEvent.Create(message.Id, type, tag, bag, message.ReceivedAtUtc, part, applied, ackRequest, sourceIndicator,
            sourceAirport, airline, flight, date, destination, data);

    private async Task<(ParsedDepartureBaggage Bag, bool IsNew)> FindOrCreateAsync(string tag, string airline, string flight, string date,
        TextMessage message, int part, CancellationToken cancellationToken)
    {
        var flightKnown = !string.IsNullOrEmpty(airline) && !string.IsNullOrEmpty(flight);
        bool Matches(ParsedDepartureBaggage b) => b.TagNumber == tag && (!flightKnown ||
            (b.AirlineCode == airline && b.FlightNumber == flight && b.FlightDate == date));

        var bag = db.ParsedDepartureBaggages.Local.FirstOrDefault(Matches);
        if (bag is null)
        {
            var query = db.ParsedDepartureBaggages.Include(b => b.Onwards).Where(b => b.TagNumber == tag);
            if (flightKnown)
                query = query.Where(b => b.AirlineCode == airline && b.FlightNumber == flight && b.FlightDate == date);
            // A message without a flight (a BPM with only .B) belongs to the bag that was touched last.
            bag = await query.OrderByDescending(b => b.UpdatedAtUtc).FirstOrDefaultAsync(cancellationToken);
        }
        if (bag is not null)
            return (bag, false);

        bag = ParsedDepartureBaggage.Create(tag, airline, flight, date, message.Id, message.ReceivedAtUtc, part);
        db.ParsedDepartureBaggages.Add(bag);
        return (bag, true);
    }

    private async Task<ParsedPassenger> UpsertPassengerAsync(DepartureBagDto d, CancellationToken cancellationToken)
    {
        var key = ParsedPassenger.BuildKey(d.PnrAddress, d.PassengerName, d.AirlineCode, d.FlightNumber, d.FlightIataDate);
        var passenger = db.ParsedPassengers.Local.FirstOrDefault(p => p.PassengerKey == key)
            ?? await db.ParsedPassengers.FirstOrDefaultAsync(p => p.PassengerKey == key, cancellationToken);
        if (passenger is null)
        {
            passenger = ParsedPassenger.Create(key, d.PassengerName, d.PnrAddress, d.AirlineCode, d.FlightNumber, d.FlightIataDate);
            db.ParsedPassengers.Add(passenger);
        }
        passenger.Apply(d.PassengerStatus == default ? null : d.PassengerStatus, d.PassengerSequenceNumber, d.PassengerSecurityNumber,
            d.PassengerClass, d.PassengerProfileStatus, d.SeatNumber);
        return passenger;
    }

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

    // The tags of .N plus the tags of .B (a BPM may name a bag only in .B).
    private static List<string> TagsOf(DepartureBagDto d)
    {
        var tags = new List<string>(d.BagTags);
        foreach (var b in d.Irregularities ?? [])
        {
            if (b.TagNumber.Length == 10 && int.TryParse(b.TagNumber.AsSpan(4), out var serial))
            {
                var count = int.TryParse(b.ConsecutiveTags, out var c) ? Math.Clamp(c, 1, _maxConsecutiveTags) : 1;
                for (var i = 0; i < count; i++)
                    tags.Add($"{b.TagNumber[..4]}{(serial + i) % Consts.BagTagSerialModulus:D6}");
            }
            else if (b.TagNumber.Length > 0)
                tags.Add(b.TagNumber);
        }
        return [.. tags.Distinct()];
    }

    private static int ParsePart(string? partNumber) => int.TryParse(partNumber, out var part) ? part : 0;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
