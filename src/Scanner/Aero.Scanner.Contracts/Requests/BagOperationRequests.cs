namespace Aero.Scanner.Contracts.Requests;

/// <summary>
/// Unload a bag. <paramref name="DeviceId"/> is the handheld's own device id, when it has one. <paramref name="FlightId"/> is the
/// flight the operator works on; when sent and the bag belongs to another flight the API answers 409.
/// <para>
/// <paramref name="ScanId"/>, on this and the other bag operations, is an id the handheld makes for one action of the operator and
/// sends again when it has to repeat the request. An action that was applied is not applied a second time: the repeat answers 200
/// with the bag as it is now, which another action may have changed since. A refused or failed request is judged anew. Using the
/// id for another bag or operation answers 409. Without it every request is a new action.
/// </para>
/// </summary>
public sealed record UnloadBagRequest(string? DeviceId, int? FlightId = null, Guid? ScanId = null);

/// <summary>Load a departure bag onto its flight. <paramref name="DeviceId"/> is the handheld's own device id, when it has one.</summary>
public sealed record LoadBagRequest(string? DeviceId, int? FlightId = null, Guid? ScanId = null);

/// <summary>
/// Force load a departure bag. <paramref name="ReasonCode"/> is the suffix of a <c>FORCE_REASON.</c> system configuration
/// key (the airport operator maintains the list there).
/// </summary>
public sealed record ForceLoadBagRequest(string ReasonCode, string? DeviceId, int FlightId, Guid? ScanId = null);
