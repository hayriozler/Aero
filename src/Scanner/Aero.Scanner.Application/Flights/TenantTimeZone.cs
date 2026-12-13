using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.Flights;

/// <summary>The time zone of the tenant's station, which decides the local date of its flights.</summary>
public interface ITenantTimeZone
{
    /// <summary>The date at the station at this UTC time.</summary>
    DateOnly LocalDate(DateTime utc);

    /// <summary>The UTC time of a time at the station.</summary>
    DateTime ToUtc(DateTime local);
}

/// <summary>The tenant setting SCANNER.TimeZone, else FLIGHT.TimeZone (IANA ids), else UTC with a warning.</summary>
public sealed class TenantTimeZone(ITenantContext tenant, ILogger<TenantTimeZone> logger) : ITenantTimeZone
{
    private TimeZoneInfo? _zone;

    public DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone ??= Resolve()));

    public DateTime ToUtc(DateTime local)
    {
        var zone = _zone ??= Resolve();
        var time = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // The hour the clocks skip in spring does not exist; a reader that reports it has not moved its clock yet.
        return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(time) ? time.AddHours(1) : time, zone);
    }

    private TimeZoneInfo Resolve()
    {
        foreach (var key in new[] { TenantInterfaceSettingConst.ScannerTimeZoneKey, TenantInterfaceSettingConst.FlightTimeZoneKey })
        {
            var id = tenant.GetSettingValue(key);
            if (string.IsNullOrWhiteSpace(id))
                continue;
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id.Trim(), out var zone))
                return zone;
            logger.LogWarning("Tenant {TenantId}: {Key} is '{TimeZone}', which is not a known time zone.", tenant.TenantId, key, id);
        }

        logger.LogWarning("Tenant {TenantId} has no usable {ScannerKey} or {FlightKey} setting; flight dates are taken in UTC.",
            tenant.TenantId, TenantInterfaceSettingConst.ScannerTimeZoneKey, TenantInterfaceSettingConst.FlightTimeZoneKey);
        return TimeZoneInfo.Utc;
    }
}
