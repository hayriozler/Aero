namespace Aero.Shared.Contracts.Messaging;

/// <summary>Values of <see cref="MessageEnvelope.Type"/>. The version is a field of its own.</summary>
public static class MessageTypes
{
    public const string DepartureBaggage = "baggage.departure";
    public const string ArrivalBaggage = "baggage.arrival";
    public const string FlightState = "baggage.flight-state";
}
