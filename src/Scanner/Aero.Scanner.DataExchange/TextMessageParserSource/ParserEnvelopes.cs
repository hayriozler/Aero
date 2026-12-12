using System.Text.Json;
using Aero.Scanner.Application.TextMessages;
using Aero.Shared.Contracts.Messaging;
using Aero.TextMessageParser.Contracts.Responses;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// Wraps the events of the parser's pull feeds in the envelope of the inbox. The message id depends only on the tenant, the stream and
/// the event id, so the same event is stored once however often it is delivered.
/// </summary>
internal static class ParserEnvelopes
{
    /// <summary>The inbox source of everything that comes from the parser.</summary>
    public const string Source = "parser";

    public const int Version = 1;

    public static MessageEnvelope For(string tenantId, ParsedMessageResponse e) =>
        Envelope(tenantId, MessageStreams.Departure, e.Id, MessageTypes.DepartureBaggage, e.EventTimeUtc ?? e.CreatedAtUtc,
            InboxKeys.Ordering(MessageStreams.Departure, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate), e);

    public static MessageEnvelope For(string tenantId, ArrivalBaggageEventResponse e) =>
        Envelope(tenantId, MessageStreams.Arrival, e.Id, MessageTypes.ArrivalBaggage, e.EventTimeUtc,
            InboxKeys.Ordering(MessageStreams.Arrival, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate), e);

    // A key of their own: a flight state that waits (for a destination the BRS does not have) must not hold back bags.
    public static MessageEnvelope For(string tenantId, FlightEventResponse e) =>
        Envelope(tenantId, MessageStreams.Flight, e.Id, MessageTypes.FlightState, e.EventTimeUtc,
            InboxKeys.Ordering(MessageStreams.Flight, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate), e);

    private static MessageEnvelope Envelope<T>(string tenantId, string stream, long eventId, string type, DateTime occurredUtc,
        string orderingKey, T data) =>
        new(MessageIds.For(tenantId, stream, eventId), type, Version, tenantId,
            new DateTimeOffset(DateTime.SpecifyKind(occurredUtc, DateTimeKind.Utc)), orderingKey,
            CorrelationId: null, CausationId: null, Replay: false, JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web));
}
