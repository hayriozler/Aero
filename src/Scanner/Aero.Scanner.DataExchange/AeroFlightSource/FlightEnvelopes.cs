using System.Text;
using System.Text.Json;
using Aero.Shared.Contracts.Messaging;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Wraps a flight update of Aero Flight for the BRS inbox, with the JSON as it was received.
internal static class FlightEnvelopes
{
    public const string Source = "aodb";
    public const int Version = 1;

    // One key for all flights: the updates of a tenant are applied in the order they were received.
    public const string OrderingKey = "flightsync";

    // No handler takes this type, so the message is dead at once and can be looked at.
    public const string Unreadable = "flight.unreadable";

    // Aero Flight gives its messages no id, so every delivery gets its own: applying a flight twice does no harm, while an id made
    // of the content would drop a flight that returns to an earlier state.
    public static MessageEnvelope For(string tenantId, string routingKey, ReadOnlyMemory<byte> body, DateTimeOffset receivedAt)
    {
        // Aero Flight publishes "{tenant}.{routing key}".
        var key = routingKey.StartsWith(tenantId + ".", StringComparison.Ordinal) ? routingKey[(tenantId.Length + 1)..] : routingKey;
        var type = key is AeroFlightSourceOptions.ArrivalDeleted or AeroFlightSourceOptions.DepartureDeleted
            ? MessageTypes.FlightDeleted
            : MessageTypes.FlightUpdated;

        JsonElement data;
        try
        {
            using var document = JsonDocument.Parse(body);
            data = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            type = Unreadable;
            data = JsonSerializer.SerializeToElement(Encoding.UTF8.GetString(body.Span));
        }

        return new MessageEnvelope(Guid.NewGuid(), type, Version, tenantId, receivedAt, OrderingKey,
            CorrelationId: null, CausationId: null, Replay: false, data);
    }
}
