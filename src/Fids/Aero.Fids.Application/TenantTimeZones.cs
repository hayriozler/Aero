using System.Collections.Concurrent;

namespace Aero.Fids.Application;

/// <summary>
/// The time zone of each tenant: FIDS's Display.TimeZone setting (TenantTimeZoneLoader), and as reported by the Flight API (the client-token response, or the
/// TenantTimeZone field of a live update). Used to decide what "today" is. Falls back to UTC until known.
/// </summary>
public interface ITenantTimeZones
{
    string Get(string tenantId);
    bool IsKnown(string tenantId);
    void Set(string tenantId, string? timeZoneId);
}

public sealed class TenantTimeZones : ITenantTimeZones
{
    private readonly ConcurrentDictionary<string, string> _zones = new(StringComparer.OrdinalIgnoreCase);

    public string Get(string tenantId) => _zones.GetValueOrDefault(tenantId) ?? "UTC";

    public bool IsKnown(string tenantId) => _zones.ContainsKey(tenantId);

    public void Set(string tenantId, string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
            _zones[tenantId] = timeZoneId;
    }
}
