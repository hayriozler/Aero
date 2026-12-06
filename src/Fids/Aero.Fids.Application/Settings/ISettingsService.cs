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

    /// <summary>The wording of each remark code (see <c>RemarkCodes</c>), saved ones over the defaults.</summary>
    Task<IReadOnlyDictionary<string, string>> GetRemarkTextsAsync(CancellationToken ct);

    /// <summary>Saves the wording. A text equal to its default is not stored. {time} stands for the remark's time.</summary>
    Task SetRemarkTextsAsync(IReadOnlyDictionary<string, string> texts, CancellationToken ct);
}
