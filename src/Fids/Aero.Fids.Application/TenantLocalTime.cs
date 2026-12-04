namespace Aero.Fids.Application;

public static class TenantLocalTime
{
    public static string Format(DateTimeOffset utc, string tenantTimeZoneId) =>
            TimeZoneInfo.ConvertTime(utc, Resolve(tenantTimeZoneId)).ToString("HH:mm");

    public static string? FormatOrNull(DateTimeOffset? utc, string tenantTimeZoneId) =>
        utc is { } value ? Format(value, tenantTimeZoneId) : null;

    public static int UtcOffsetMinutes(DateTimeOffset utc, string tenantTimeZoneId) =>
        (int)Resolve(tenantTimeZoneId).GetUtcOffset(utc).TotalMinutes;

    /// <summary>The calendar date at the tenant, for an instant. An unknown time zone falls back to UTC.</summary>
    public static DateOnly DateOf(DateTimeOffset utc, string tenantTimeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Resolve(tenantTimeZoneId)).DateTime);

    private static TimeZoneInfo Resolve(string tenantTimeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(tenantTimeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
