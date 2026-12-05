namespace Aero.Flight.Contracts.Settings;

public sealed record SettingResponse(
    string Name, string? Description, string? Value, string? ConfigType, bool IsVisible, bool IsUpdateable);

public sealed record SettingRequest(string Name, string Value, string? ConfigType, string? Description);
