namespace Aero.Flight.Domain.Ops;

// An invoiced flight is final: nothing on it or under it changes, its status included.
public sealed class BilledFlightException(string flight) : InvalidOperationException($"{flight} is invoiced and can no longer be changed.");
