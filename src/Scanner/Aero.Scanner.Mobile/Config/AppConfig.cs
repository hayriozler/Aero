using System.Text.Json;

namespace Aero.Scanner.Mobile.Config;

public sealed record AppConfig(
    string HhtName,
    string Tenant,
    string GatewayUrl,
    string Language,
    string? DeviceKey = null)
{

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

        // The installation key is kept out of git: appsettings.device.local.json (ignored) overrides the base file.
        using var local = asm.GetManifestResourceStream("Aero.Scanner.Mobile.appsettings.device.local.json");
        if (local is not null
            && JsonSerializer.Deserialize<DeviceAccount>(local, _options) is { } account
            && !string.IsNullOrWhiteSpace(account.DeviceKey))
        {
            config = config with { DeviceKey = account.DeviceKey };
        }

        return config;
    }

    private sealed record DeviceAccount(string? DeviceKey);

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(HhtName))
            errors.Add("HhtName must be set in appsettings.json");
        if (string.IsNullOrWhiteSpace(Tenant))
            errors.Add("Tenant must be set in appsettings.json");
        if (string.IsNullOrWhiteSpace(GatewayUrl))
            errors.Add("GatewayUrl must be set in appsettings.json");
        if (string.IsNullOrWhiteSpace(DeviceKey))
            errors.Add("DeviceKey must be set (appsettings.device.local.json)");
        return errors;
    }
}
