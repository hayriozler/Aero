namespace Aero.Fids.Domain.Settings;

public static class FidsSettingKeys
{
    // The tenant's time zone (IANA id), copied by the FIDS migrations from the catalog's FIDS.TimeZone setting.
    public const string TimeZone = "Display.TimeZone";

    // JSON object tone name -> CSS colour ("ok", "info", "warn", "alert", "muted"). Tones not in it keep their default.
    public const string RemarkColors = "Display.RemarkColors";

    // The language of the screens that do not name one: a code of ScreenTexts.Languages ("en", "tr"). English when not set.
    public const string DefaultLanguage = "Display.Language";
}
