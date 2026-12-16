namespace Aero.Flight.Contracts.Topology;

public static class ExchangeNames
{
    /// <summary>Messages sent to Flight.</summary>
    public const string Commands = "aeroflight.commands";

    /// <summary>Flight changes published by Flight.</summary>
    public const string Events = "aeroflight.events";

    /// <summary>Metadata changes published by Flight.</summary>
    public const string MetadataEvents = "aeroflight.metadata-events";
}
