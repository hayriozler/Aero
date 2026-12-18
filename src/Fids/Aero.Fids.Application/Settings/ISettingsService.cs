using Aero.Fids.Domain.Settings;

namespace Aero.Fids.Application.Settings;

public interface ISettingsService
{
    /// <summary>The tenant's display time zone: what "today" and the clock on the screens use.</summary>
    Task<string> GetTimeZoneAsync(CancellationToken ct);

    Task SetTimeZoneAsync(string timeZoneId, CancellationToken ct);

    /// <summary>The colour of each remark tone ("ok", "info", "warn", "alert", "muted"), saved ones over the defaults.</summary>
    Task<IReadOnlyDictionary<string, string>> GetRemarkColorsAsync(CancellationToken ct);

    /// <summary>Saves the colours (#rgb or #rrggbb). A colour equal to its default is not stored, so the default can change later.</summary>
    Task SetRemarkColorsAsync(IReadOnlyDictionary<string, string> colors, CancellationToken ct);

    /// <summary>The language of the screens that do not name one (a code such as "en" or "de").</summary>
    Task<string> GetDefaultLanguageAsync(CancellationToken ct);

    Task SetDefaultLanguageAsync(string language, CancellationToken ct);

    /// <summary>Seconds a screen shows each airport of a flight with more than one route airport.</summary>
    Task<int> GetRouteRotationSecondsAsync(CancellationToken ct);

    /// <summary>Saves the interval; it must be between <see cref="RouteRotation.MinSeconds"/> and <see cref="RouteRotation.MaxSeconds"/>.</summary>
    Task SetRouteRotationSecondsAsync(int seconds, CancellationToken ct);

    Task<LanguageRotation> GetLanguageRotationAsync(CancellationToken ct);

    /// <summary>
    /// Saves the rotation. Turned on, it needs at least two of the airport's languages and between
    /// <see cref="LanguageRotation.MinSeconds"/> and <see cref="LanguageRotation.MaxSeconds"/> seconds for each.
    /// </summary>
    Task SetLanguageRotationAsync(LanguageRotation rotation, CancellationToken ct);
}
