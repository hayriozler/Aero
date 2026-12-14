using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Turns one parsed message into events: one <see cref="DepartureBaggageEvent"/> or <see cref="ArrivalBaggageEvent"/> per bag,
/// and the flight event of a BCM. Nothing is saved here: the processor saves everything with the text message status in one
/// transaction.
/// </summary>
/// <remarks>
/// No bag state is kept and there is no order check: every message is published as it is processed, which is in the order of
/// receipt with one parser instance.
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
                        _arrivalWriter.Apply(message, entry);
                    else
                        ApplyDeparture(message, entry);
                }
                break;
            case BagRemovalDto arrivalRemoval when BagMessageRouting.SideOf(arrivalRemoval) == BagSide.Arrival:
                _arrivalWriter.Apply(message, arrivalRemoval);
                break;
            case BagRemovalDto removal:
                ApplyRemoval(message, removal);
                break;
            case BcmDto bcm:
                // The BCM stays in the bag events as before; the flight state has events of its own.
                await _flightWriter.ApplyAsync(message, bcm, cancellationToken);
                db.DepartureBaggageEvents.Add(DepartureBaggageEvent.Create(message.Id, message.Header.RoutingKey, null,
                    message.ReceivedAtUtc, ParsePart(bcm.PartNumber), bcm.AckRequest, bcm.SourceIndicator,
                    bcm.SourceAirportCode, bcm.AirlineCode, bcm.FlightNumber, bcm.FlightIataDate,
                    FlightDateResolver.Resolve(bcm.FlightIataDate, message.ReceivedAtUtc), null, new BaggageEventData()));
                break;
        }
    }

    // BSM, BSM CHG and BPM: one event per bag.
    private void ApplyDeparture(TextMessage message, DepartureBagDto d)
    {
        var type = message.Header.RoutingKey;
        var data = BuildData(d) with { Tag = type == Consts.BPM ? EventTagData.Of(d) : null };
        var tags = BagMessageRouting.TagsOf(d);
        var day = FlightDateResolver.Resolve(d.FlightIataDate, message.ReceivedAtUtc);

        // A container move (.U only) names no bag: one event without a tag keeps it.
        foreach (var tag in tags.Count == 0 ? [null] : tags.ConvertAll(x => (string?)x))
        {
            db.DepartureBaggageEvents.Add(NewEvent(message, type, tag, ParsePart(d.PartNumber), d.AckRequest, d.SourceIndicator,
                d.SourceAirportCode, d.AirlineCode, d.FlightNumber, d.FlightIataDate, day, d.Destination, data));
        }
    }

    // BSM DEL and BUM.
    private void ApplyRemoval(TextMessage message, BagRemovalDto r)
    {
        var day = FlightDateResolver.Resolve(r.FlightIataDate, message.ReceivedAtUtc);

        foreach (var tag in r.BagTags.Distinct())
        {
            db.DepartureBaggageEvents.Add(NewEvent(message, message.Header.RoutingKey, tag, ParsePart(r.PartNumber), r.AckRequest,
                r.SourceIndicator, r.SourceAirportCode, r.AirlineCode, r.FlightNumber, r.FlightIataDate, day, r.Destination,
                new BaggageEventData()));
        }
    }

    private static DepartureBaggageEvent NewEvent(TextMessage message, string type, string? tag, int part,
        char? ackRequest, char? sourceIndicator, string sourceAirport, string airline, string flight, string date,
        DateOnly? day, string? destination, BaggageEventData data) =>
        DepartureBaggageEvent.Create(message.Id, type, tag, message.ReceivedAtUtc, part, ackRequest, sourceIndicator,
            sourceAirport, airline, flight, date, day, destination, data);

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
