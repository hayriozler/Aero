using System.Globalization;
using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Publishing;

/// <summary>
/// The message of each parsed event. The message id depends only on the tenant, the stream and the event id
/// (<see cref="MessageIds"/>), so an event that is published again is the same message to the receiver.
/// </summary>
public static class ParsedEventMessages
{
    public static MessageEnvelope For(string tenantId, DepartureBaggageEvent e) =>
        Envelope(tenantId, MessageStreams.Departure, e.Id, MessageTypes.DepartureBaggage, e.EventTimeUtc,
            OrderingKey(MessageStreams.Departure, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate), Response(e));

    public static MessageEnvelope For(string tenantId, ArrivalBaggageEvent e) =>
        Envelope(tenantId, MessageStreams.Arrival, e.Id, MessageTypes.ArrivalBaggage, e.EventTimeUtc,
            OrderingKey(MessageStreams.Arrival, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate), Response(e));

    public static MessageEnvelope For(string tenantId, DepartureFlightEvent e) =>
        Envelope(tenantId, MessageStreams.Flight, e.Id, MessageTypes.FlightState, e.EventTimeUtc,
            OrderingKey(MessageStreams.Flight, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate), Response(e));

    public static ParsedMessageResponse Response(DepartureBaggageEvent e)
    {
        var data = e.ReadData();
        return new(
            e.Id, e.TextMessageId, e.MessageType, e.AckRequest, e.SourceIndicator, e.SourceAirport,
            e.AirlineCode, e.FlightNumber, e.FlightDate, e.Destination,
            data.AuthorityToLoad, data.AuthorityToTransport, data.BagTagStatus,
            e.TagNumber is null ? [] : [e.TagNumber],
            [.. data.Onwards.Select(o => new ParsedOnwardFlightResponse(o.AirlineCode, o.FlightNumber, o.FlightDate, o.Destination, o.Class))],
            Passenger(data.Passenger),
            Weight(data.Weight),
            e.CreatedAtUtc,
            data.Inbounds is { Count: > 0 } ? Inbounds(data.Inbounds) : null,
            e.FlightDay,
            e.EventTimeUtc,
            e.Applied,
            Processing(data.Processing, data.Tag));
    }

    public static ArrivalBaggageEventResponse Response(ArrivalBaggageEvent e)
    {
        var data = e.ReadData();
        return new(
            e.Id, e.TextMessageId, e.MessageType, e.EventTimeUtc, e.AckRequest, e.SourceIndicator, e.SourceAirport,
            e.AirlineCode, e.FlightNumber, e.FlightDate, e.Origin, data.Inbounds.LastOrDefault()?.Class, e.TagNumber, data.PnrAddress,
            Inbounds(data.Inbounds),
            Passenger(data.Passenger),
            Weight(data.Weight),
            e.CreatedAtUtc, e.FlightDay, e.Applied,
            Processing(data.Processing, data.Tag));
    }

    /// <summary>The event must be loaded with its flight and the flight's destinations, when it has one.</summary>
    public static FlightEventResponse Response(DepartureFlightEvent e) =>
        new(e.Id, e.TextMessageId, e.MessageType, e.EventTimeUtc, e.AckRequest, e.SourceIndicator, e.AirlineCode,
            e.FlightNumber, e.FlightDate, e.Airport, e.Destination,
            e.Flight?.NextDestination, e.Flight?.FinalDestination,
            e.Flight is null ? (e.Destination is null ? [] : [e.Destination]) : [.. e.Flight.Destinations.OrderBy(d => d.Sequence).Select(d => d.Airport)],
            e.CreatedAtUtc, e.FlightDay);

    // Informational: the receiver decides what it keeps in order.
    private static string OrderingKey(string stream, string airline, string number, DateOnly? day, string date) =>
        $"{stream}:{airline}{number}:{day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? date}";

    private static MessageEnvelope Envelope<T>(string tenantId, string stream, long eventId, string type, DateTime occurredUtc,
        string orderingKey, T data) =>
        new(MessageIds.For(tenantId, stream, eventId), type, BaggageTopology.Version, tenantId,
            new DateTimeOffset(DateTime.SpecifyKind(occurredUtc, DateTimeKind.Utc)), orderingKey,
            CorrelationId: null, CausationId: null, Replay: false, JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web));

    private static ParsedPassengerResponse? Passenger(EventPassenger? p) =>
        p is null
            ? null
            : new ParsedPassengerResponse(p.Status, p.Name, p.SequenceNumber, p.SecurityNumber, p.Class, p.ProfileStatus, p.SeatNumber);

    private static ParsedBaggageWeightResponse? Weight(EventWeight? w) =>
        w is null
            ? null
            : new ParsedBaggageWeightResponse(w.Indicator, w.CheckedBagCount, w.CheckedWeight, w.UncheckedWeight, w.Unit, w.Length,
                w.Width, w.Height, w.BaggageTypeCode);

    private static List<ParsedInboundFlightResponse> Inbounds(List<EventInbound> inbounds) =>
        [.. inbounds.Select(i => new ParsedInboundFlightResponse(i.AirlineCode, i.FlightNumber, i.FlightDate, i.Origin, i.Class))];

    private static ParsedProcessingResponse? Processing(EventProcessing? processing, EventTag? tag)
    {
        if (processing?.Info is null && tag is null)
            return null;

        var info = processing?.Info;
        return new ParsedProcessingResponse(NullIfEmpty(info?.SecondaryCode), NullIfEmpty(info?.AgentId), NullIfEmpty(info?.ScannerId),
            NullIfEmpty(info?.ReadLocation), NullIfEmpty(info?.SendLocation), NullIfEmpty(info?.Date), NullIfEmpty(info?.Time),
            tag is null
                ? null
                : new ParsedTagProcessingResponse(tag.LoadUnit, tag.Compartment, tag.LoadSequence, tag.StatusCode,
                    [.. tag.Screening.Select(x => new ParsedScreeningResponse(x.Instruction, x.Result, x.Reason, x.Method, x.Autograph, x.FreeText))]));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
