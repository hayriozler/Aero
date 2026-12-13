using System.Text.Json;
using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Turns a parsed inbound-only (terminating) bag message into arrival bag state: one <see cref="ParsedArrivalBaggage"/> per bag
/// (created or updated), the <see cref="ParsedPassenger"/> it belongs to and one <see cref="ArrivalBaggageEvent"/> per bag as history.
/// Which messages come here is decided in <see cref="BagMessageRouting"/>. Nothing is saved here: the processor saves everything with
/// the text message status in one transaction, and the unique indexes on the bag and the passenger are the final guard against a
/// concurrent insert of the same row.
/// </summary>
/// <remarks>
/// Same rules as the departure writer. Order: each bag remembers the message time and .V part number of the last message applied; an
/// older message is only written to the history (Applied = false), so an older BSM cannot overwrite a newer BSM CHG or BSM DEL.
/// Repeats: a bag is found by tag + inbound flight + date, so the same message applied twice gives the same row.
/// <para>
/// The inbound flight is the last .I element of the message (the flight that brings the bag to the arrival airport; earlier .I elements
/// are earlier legs and stay in the event data). Its airline, number, date, origin and class are stored on the bag. There is no arrival
/// flight table: a BCM is about departures only and nothing else says that an inbound flight opened or closed.
/// </para>
/// <para>
/// Skipped, with reason: a BPM changes no status (it only adds processing data, like on the departure side); a BUM always carries .F, so
/// it never gets here; the .P/.S passenger data is applied only when the message has a passenger name.
/// </para>
/// </remarks>
internal sealed class ParsedArrivalBaggageWriter(ITextMessageParserDbContext db)
{
    // BSM, BSM CHG and BPM: create or update the bag, link the passenger, add BPM processing data.
    public async Task ApplyAsync(TextMessage message, DepartureBagDto d, CancellationToken cancellationToken)
    {
        var type = message.Header.RoutingKey;
        var at = message.ReceivedAtUtc;
        var part = ParsePart(d.PartNumber);
        var inbound = d.Inbounds![^1];
        var day = FlightDateResolver.Resolve(inbound.FlightIataDate, at);
        var data = BuildData(d) with { Tag = type == Consts.BPM ? EventTagData.Of(d) : null };
        ParsedPassenger? passenger = null;

        foreach (var tag in BagMessageRouting.TagsOf(d))
        {
            var (bag, isNew) = await FindOrCreateAsync(tag, inbound, day, message, part, cancellationToken);
            var applied = isNew || bag.IsNewerOrSame(at, part, message.Id);
            if (applied)
            {
                bag.ApplyArrival(inbound.Origin, inbound.Class, d.SourceAirportCode, d.SourceIndicator);
                if (d.BaggageWeight is { } w)
                    bag.ApplyWeight(w.PiecesWeightIndicator, w.NumberOfCheckedBag, w.CheckedWeight, w.UncheckedWeight, w.Unit);
                // A BPM only adds processing data. A BSM or BSM CHG states the bag is expected (again).
                if (type != Consts.BPM)
                    bag.SetStatus(BaggageStatus.Active, at);
                if (data.Processing is not null)
                    bag.SetProcessingData(JsonSerializer.Serialize(data.Processing, BaggageEventData.JsonOptions));
                if (!string.IsNullOrWhiteSpace(d.PassengerName))
                {
                    passenger ??= await PassengerUpsert.UpsertAsync(db, d.PnrAddress, d.PassengerName, inbound.AirlineCode, inbound.FlightNumber,
                        inbound.FlightIataDate, day, d.PassengerStatus == default ? null : d.PassengerStatus, d.PassengerSequenceNumber,
                        d.PassengerSecurityNumber, d.PassengerClass, d.PassengerProfileStatus, d.SeatNumber, cancellationToken);
                    bag.LinkPassenger(passenger);
                }
                bag.Stamp(at, part, message.Id);
            }
            db.ArrivalBaggageEvents.Add(NewEvent(message, type, tag, bag, applied, part, d.AckRequest, d.SourceIndicator, d.SourceAirportCode, inbound, day, data));
        }
    }

    // BSM DEL marks the bag deleted. A bag that is not known yet is created in that state, so a later (older) BSM cannot bring it back.
    public async Task ApplyAsync(TextMessage message, BagRemovalDto r, CancellationToken cancellationToken)
    {
        var type = message.Header.RoutingKey;
        var at = message.ReceivedAtUtc;
        var part = ParsePart(r.PartNumber);
        var inbound = r.Inbounds![^1];
        var day = FlightDateResolver.Resolve(inbound.FlightIataDate, at);
        var data = BuildData(r.Inbounds);

        foreach (var tag in r.BagTags.Distinct())
        {
            var (bag, isNew) = await FindOrCreateAsync(tag, inbound, day, message, part, cancellationToken);
            var applied = isNew || bag.IsNewerOrSame(at, part, message.Id);
            if (applied)
            {
                bag.ApplyArrival(inbound.Origin, inbound.Class, r.SourceAirportCode, r.SourceIndicator);
                bag.SetStatus(BaggageStatus.Deleted, at);
                bag.Stamp(at, part, message.Id);
            }
            db.ArrivalBaggageEvents.Add(NewEvent(message, type, tag, bag, applied, part, r.AckRequest, r.SourceIndicator, r.SourceAirportCode, inbound, day, data));
        }
    }

    private static ArrivalBaggageEvent NewEvent(TextMessage message, string type, string tag, ParsedArrivalBaggage bag, bool applied, int part,
        char? ackRequest, char? sourceIndicator, string arrivalAirport, InboundFlightDto inbound, DateOnly? day, ArrivalBaggageEventData data) =>
        ArrivalBaggageEvent.Create(message.Id, type, tag, bag, message.ReceivedAtUtc, part, applied, ackRequest, sourceIndicator, arrivalAirport,
            inbound.AirlineCode, inbound.FlightNumber, inbound.FlightIataDate, day, inbound.Origin, data);

    private async Task<(ParsedArrivalBaggage Bag, bool IsNew)> FindOrCreateAsync(string tag, InboundFlightDto inbound, DateOnly? day, TextMessage message, int part,
        CancellationToken cancellationToken)
    {
        bool Matches(ParsedArrivalBaggage b) => b.TagNumber == tag && b.AirlineCode == inbound.AirlineCode
            && b.FlightNumber == inbound.FlightNumber && b.FlightDay == day && b.FlightDate == inbound.FlightIataDate;

        var bag = db.ParsedArrivalBaggages.Local.FirstOrDefault(Matches)
            ?? await db.ParsedArrivalBaggages.FirstOrDefaultAsync(b => b.TagNumber == tag && b.AirlineCode == inbound.AirlineCode
                && b.FlightNumber == inbound.FlightNumber && b.FlightDay == day && b.FlightDate == inbound.FlightIataDate, cancellationToken);
        if (bag is not null)
            return (bag, false);

        bag = ParsedArrivalBaggage.Create(tag, inbound.AirlineCode, inbound.FlightNumber, inbound.FlightIataDate, day, message.Id, message.ReceivedAtUtc, part);
        db.ParsedArrivalBaggages.Add(bag);
        return (bag, true);
    }

    private static ArrivalBaggageEventData BuildData(DepartureBagDto d)
    {
        var hasProcessing = d.ProcessingInfo is not null || d.LoadUnits is { Count: > 0 } || d.Irregularities is { Count: > 0 }
            || d.LoadSequenceNumbers is { Count: > 0 };
        return BuildData(d.Inbounds!) with
        {
            PnrAddress = d.PnrAddress,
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

    private static ArrivalBaggageEventData BuildData(List<InboundFlightDto> inbounds) =>
        new() { Inbounds = [.. inbounds.Select(i => new EventInbound(i.AirlineCode, i.FlightNumber, i.FlightIataDate, i.Origin, i.Class))] };

    private static int ParsePart(string? partNumber) => int.TryParse(partNumber, out var part) ? part : 0;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
