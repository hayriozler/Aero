using System.Text.Json;

namespace Aero.Scanner.Mobile.Config;

public sealed record AppConfig(
    string HhtName,
    string Tenant,
    string GatewayUrl,
    string ExitPassword,
    string Language,
    string? DeviceUsername = null,
    string? DevicePassword = null)
{
    /// <summary>The device signs itself in with this account, so nobody types a user name at start-up.</summary>
    public bool HasDeviceAccount => !string.IsNullOrWhiteSpace(DeviceUsername) && !string.IsNullOrEmpty(DevicePassword);

    private static readonly JsonSerializerOptions _jsonSerializerOptions = new() { PropertyNameCaseInsensitive = true };
    public static AppConfig Load()
    {
        var asm = typeof(AppConfig).Assembly;
        using var stream = asm.GetManifestResourceStream("Aero.Scanner.Mobile.appsettings.json")
            ?? throw new InvalidOperationException("appsettings.json not found as embedded resource.");
        JsonSerializerOptions _options = _jsonSerializerOptions;
        var config = JsonSerializer.Deserialize<AppConfig>(stream,
            _options)
            ?? throw new InvalidOperationException("appsettings.json could not be deserialized.");

        return config;
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(HhtName))
            errors.Add("HhtName must be set in appsettings.json");
        if (string.IsNullOrWhiteSpace(Tenant))
            errors.Add("Tenant must be set in appsettings.json");
        if (string.IsNullOrWhiteSpace(GatewayUrl))
            errors.Add("GatewayUrl must be set in appsettings.json");
        return errors;
    }
}
