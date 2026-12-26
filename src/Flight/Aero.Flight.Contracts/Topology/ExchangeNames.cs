namespace Aero.Flight.Contracts.Topology;

public static class ExchangeNames
{
    /// <summary>Messages sent to Flight.</summary>
    public const string Commands = "aeroflight.commands";

    /// <summary>Flight changes published by Flight.</summary>
    public const string Events = "aeroflight.events";

    /// <summary>Metadata changes published by Flight.</summary>
    public const string MetadataEvents = "aeroflight.metadata-events";

    /// <summary>Dataset requests sent to Flight (flights, metadata). Not <see cref="Commands"/>: that one feeds the inbox.</summary>
    public const string DatasetRequests = "aeroflight.dataset-requests";

    /// <summary>The answers to dataset requests; the routing key is "{service}.{requestId}".</summary>
    public const string DatasetReplies = "aeroflight.dataset-replies";
}
