using System.Text.Json;
using Aero.Scanner.Application.TextMessages;
using Aero.Shared.Contracts.Messaging;
using Aero.TextMessageParser.Contracts.Responses;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// The inbox envelope of a parser event. The message id depends only on the tenant, the stream and the event id, so the same
/// event is stored once however often it is delivered, also when an earlier version had already pulled it. The ordering key
/// is the BRS's own: a flight on one date, with the flight number in the BRS form.
/// </summary>
internal static class ParserEnvelopes
{
    /// <summary>The inbox source of everything that comes from the parser.</summary>
    public const string Source = "parser";

    public const int Version = BaggageTopology.Version;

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

    /// <summary>
    /// The envelope to store for a message body from the broker. Null when it is not a message of this tenant that this
    /// version reads: it cannot be read, has another version or type, or lacks what every event has.
    /// </summary>
    public static MessageEnvelope? FromBroker(string tenantId, ReadOnlySpan<byte> body)
    {
        try
        {
            var message = JsonSerializer.Deserialize<MessageEnvelope>(body, JsonSerializerOptions.Web);
            if (message is not { Version: Version, Data.ValueKind: JsonValueKind.Object }
                || !string.Equals(message.TenantId, tenantId, StringComparison.OrdinalIgnoreCase))
                return null;

            return message.Type switch
            {
                MessageTypes.DepartureBaggage => Data<ParsedMessageResponse>(message) is { Id: > 0, AirlineCode: not null, FlightNumber: not null, MessageType: not null, BagTags: not null } e
                    ? For(tenantId, e) : null,
                MessageTypes.ArrivalBaggage => Data<ArrivalBaggageEventResponse>(message) is { Id: > 0, AirlineCode: not null, FlightNumber: not null, MessageType: not null, TagNumber: not null } e
                    ? For(tenantId, e) : null,
                MessageTypes.FlightState => Data<FlightEventResponse>(message) is { Id: > 0, AirlineCode: not null, FlightNumber: not null, MessageType: not null } e
                    ? For(tenantId, e) : null,
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T? Data<T>(MessageEnvelope message) where T : class => message.Data.Deserialize<T>(JsonSerializerOptions.Web);

    private static MessageEnvelope Envelope<T>(string tenantId, string stream, long eventId, string type, DateTime occurredUtc,
        string orderingKey, T data) =>
        new(MessageIds.For(tenantId, stream, eventId), type, Version, tenantId,
            new DateTimeOffset(DateTime.SpecifyKind(occurredUtc, DateTimeKind.Utc)), orderingKey,
            CorrelationId: null, CausationId: null, Replay: false, JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web));
}
