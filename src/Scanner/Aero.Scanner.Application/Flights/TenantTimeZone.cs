using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.Flights;

/// <summary>The time zone of the tenant's station, which decides the local date of its flights.</summary>
public interface ITenantTimeZone
{
    /// <summary>The date at the station at this UTC time.</summary>
    DateOnly LocalDate(DateTime utc);
}

/// <summary>The tenant setting SCANNER.TimeZone, else FLIGHT.TimeZone (IANA ids), else UTC with a warning.</summary>
public sealed class TenantTimeZone(ITenantContext tenant, ILogger<TenantTimeZone> logger) : ITenantTimeZone
{
    private TimeZoneInfo? _zone;

    public DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone ??= Resolve()));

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
