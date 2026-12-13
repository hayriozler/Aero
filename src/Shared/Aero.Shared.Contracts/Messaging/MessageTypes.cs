namespace Aero.Shared.Contracts.Messaging;

/// <summary>Values of <see cref="MessageEnvelope.Type"/>. The version is a field of its own.</summary>
public static class MessageTypes
{
    public const string DepartureBaggage = "baggage.departure";
    public const string ArrivalBaggage = "baggage.arrival";
    public const string FlightState = "baggage.flight-state";

    /// <summary>A flight as the flight system now has it, and a flight the flight system deleted.</summary>
    public const string FlightUpdated = "flight.updated";
    public const string FlightDeleted = "flight.deleted";

    /// <summary>What a handheld did to a bag. The message id is the scan id the handheld made.</summary>
    public const string ScanLoad = "scan.load";
    public const string ScanForceLoad = "scan.force-load";
    public const string ScanUnload = "scan.unload";
}
