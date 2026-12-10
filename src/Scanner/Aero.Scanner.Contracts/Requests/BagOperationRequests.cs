namespace Aero.Scanner.Contracts.Requests;

/// <summary>Unload a departure bag. <paramref name="DeviceId"/> is the handheld's own device id, when it has one.</summary>
public sealed record UnloadBagRequest(string? DeviceId);

/// <summary>Load a departure bag onto its flight. <paramref name="DeviceId"/> is the handheld's own device id, when it has one.</summary>
public sealed record LoadBagRequest(string? DeviceId);

/// <summary>
/// Force load a departure bag. <paramref name="ReasonCode"/> is the suffix of a <c>FORCE_REASON.</c> system configuration
/// key (the airport operator maintains the list there).
/// </summary>
public sealed record ForceLoadBagRequest(string ReasonCode, string? DeviceId);
