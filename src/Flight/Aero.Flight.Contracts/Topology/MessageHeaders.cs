namespace Aero.Flight.Contracts.Topology;

// AMQP message-property header keys — distinct from TenantClaimTypes (HTTP auth claims): these
// only carry meaning inside a RabbitMQ message's BasicProperties.Headers, not an ASP.NET
// ClaimsPrincipal. They happen to share the literal "tenant" today, but are free to diverge since
// they're two different protocols.
public static class MessageHeaders
{
    public const string Tenant = "tenant";

    // Dataset messages. The request carries its id and the service to answer in headers too, so that Flight can answer
    // (with an error) a request whose body it cannot read.
    public const string RequestId = "x-request-id";
    public const string ReplyService = "x-reply-service";

    /// <summary>On a reply: the dataset it answers.</summary>
    public const string Dataset = "x-dataset";

    /// <summary>On a gzip reply: the size of the JSON before compression.</summary>
    public const string UncompressedBytes = "x-uncompressed-bytes";
}
