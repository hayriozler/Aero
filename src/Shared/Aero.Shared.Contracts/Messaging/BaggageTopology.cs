namespace Aero.Shared.Contracts.Messaging;

/// <summary>
/// How the events of the Text Message Parser travel over RabbitMQ to the BRS: one topic exchange, the routing key
/// "{tenant}.{message type}" and one durable queue per tenant, which the consumer declares. The body is a
/// <see cref="MessageEnvelope"/>; the tenant is also in the header "tenant".
/// </summary>
public static class BaggageTopology
{
    public const string Exchange = "aero.baggage.events";

    public const string TenantHeader = "tenant";

    /// <summary>The <see cref="MessageEnvelope.Version"/> of the baggage and flight state messages.</summary>
    public const int Version = 1;

    public static string Queue(string tenantId) => "aeroscanner.baggage." + tenantId;

    /// <summary><paramref name="messageType"/> is one of the baggage types of <see cref="MessageTypes"/>.</summary>
    public static string RoutingKey(string tenantId, string messageType) => $"{tenantId}.{messageType}";

    public static string BindingKey(string tenantId) => tenantId + ".baggage.*";
}
