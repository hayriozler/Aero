namespace Aero.Scanner.Contracts.Consts;

/// <summary>Keys of the system configuration (settings) table that the code itself relies on.</summary>
public static class ScannerSettingKeys
{
    /// <summary>
    /// Password the handheld asks for before it closes the app. The stored value is a hash: writing the setting hashes it,
    /// reading the settings never returns it, and the handheld checks a typed password against it on the server.
    /// </summary>
    public const string ExitPassword = "ExitPassword";

    /// <summary>
    /// Key every handheld of the tenant presents to get its device token. Stored as a hash like <see cref="ExitPassword"/>;
    /// the plain key goes into the handheld's appsettings.device.local.json.
    /// </summary>
    public const string DeviceKey = "DeviceKey";

    /// <summary>
    /// "true": a container scan in a BPM (a .U without a compartment, or a container build point) counts as loaded on the
    /// aircraft. Off unless set.
    /// </summary>
    public const string ContainerLoads = "TRACK.CONTAINER_LOADS";

    /// <summary>Settings whose value is a hash: written hashed, never returned to a client.</summary>
    public static bool IsSecret(string key) =>
        string.Equals(key, ExitPassword, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, DeviceKey, StringComparison.OrdinalIgnoreCase);
}
