namespace Aero.Scanner.Contracts.Requests;

/// <summary>
/// Unload a bag. <paramref name="DeviceId"/> is the handheld's own device id, when it has one. <paramref name="FlightId"/> is the
/// flight the operator works on; when sent and the bag belongs to another flight the API answers 409.
/// </summary>
public sealed record UnloadBagRequest(string? DeviceId, int? FlightId = null);

/// <summary>Load a departure bag onto its flight. <paramref name="DeviceId"/> is the handheld's own device id, when it has one.</summary>
public sealed record LoadBagRequest(string? DeviceId, int? FlightId = null);

/// <summary>
/// Force load a departure bag. <paramref name="ReasonCode"/> is the suffix of a <c>FORCE_REASON.</c> system configuration
/// key (the airport operator maintains the list there).
/// </summary>
public sealed record ForceLoadBagRequest(string ReasonCode, string? DeviceId, int FlightId);
