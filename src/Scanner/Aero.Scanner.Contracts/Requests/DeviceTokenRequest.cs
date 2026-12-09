namespace Aero.Scanner.Contracts.Requests;

/// <summary>A registered handheld asks for an access token. <paramref name="DeviceKey"/> is the shared key of the installation.</summary>
public sealed record DeviceTokenRequest(string DeviceId, string DeviceKey);
