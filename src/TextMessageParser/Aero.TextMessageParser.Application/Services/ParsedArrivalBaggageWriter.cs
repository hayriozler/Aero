using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Turns a parsed inbound-only (terminating) bag message into one <see cref="ArrivalBaggageEvent"/> per bag. Which messages come
/// here is decided in <see cref="BagMessageRouting"/>. Nothing is saved here.
/// </summary>
/// <remarks>
/// The inbound flight is the last .I element of the message (the flight that brings the bag to the arrival airport; earlier .I
/// elements are earlier legs and stay in the event data). Its airline, number, date and origin are on the event.
/// A BUM always carries .F, so it never gets here.
/// </remarks>
internal sealed class ParsedArrivalBaggageWriter(ITextMessageParserDbContext db)
{
    // BSM, BSM CHG and BPM.
    public void Apply(TextMessage message, DepartureBagDto d)
    {
        var type = message.Header.RoutingKey;
        var inbound = d.Inbounds![^1];
        var day = FlightDateResolver.Resolve(inbound.FlightIataDate, message.ReceivedAtUtc);
        var data = BuildData(d) with { Tag = type == Consts.BPM ? EventTagData.Of(d) : null };

        foreach (var tag in BagMessageRouting.TagsOf(d))
        {
            db.ArrivalBaggageEvents.Add(NewEvent(message, type, tag, ParsePart(d.PartNumber), d.AckRequest, d.SourceIndicator,
                d.SourceAirportCode, inbound, day, data));
        }
    }

    // BSM DEL.
    public void Apply(TextMessage message, BagRemovalDto r)
    {
        var inbound = r.Inbounds![^1];
        var day = FlightDateResolver.Resolve(inbound.FlightIataDate, message.ReceivedAtUtc);
        var data = BuildData(r.Inbounds);

        foreach (var tag in r.BagTags.Distinct())
        {
            db.ArrivalBaggageEvents.Add(NewEvent(message, message.Header.RoutingKey, tag, ParsePart(r.PartNumber), r.AckRequest,
                r.SourceIndicator, r.SourceAirportCode, inbound, day, data));
        }
    }

    private static ArrivalBaggageEvent NewEvent(TextMessage message, string type, string tag, int part,
        char? ackRequest, char? sourceIndicator, string arrivalAirport, InboundFlightDto inbound, DateOnly? day, ArrivalBaggageEventData data) =>
        ArrivalBaggageEvent.Create(message.Id, type, tag, message.ReceivedAtUtc, part, ackRequest, sourceIndicator, arrivalAirport,
            inbound.AirlineCode, inbound.FlightNumber, inbound.FlightIataDate, day, inbound.Origin, data);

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
