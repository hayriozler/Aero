namespace Aero.Flight.Domain.Ops;

// A billed flight is final: nothing on it or under it changes, its status included.
public sealed class BilledFlightException(string flight) : InvalidOperationException($"{flight} is billed and can no longer be changed.");
