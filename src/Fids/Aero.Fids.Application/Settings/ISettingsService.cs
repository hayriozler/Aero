namespace Aero.Fids.Application.Settings;

public interface ISettingsService
{
    /// <summary>The tenant's display time zone: what "today" and the clock on the screens use.</summary>
    Task<string> GetTimeZoneAsync(CancellationToken ct);

    Task SetTimeZoneAsync(string timeZoneId, CancellationToken ct);
}
