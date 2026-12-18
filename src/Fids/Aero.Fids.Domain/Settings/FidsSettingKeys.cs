namespace Aero.Fids.Domain.Settings;

public static class FidsSettingKeys
{
    // The tenant's time zone (IANA id), copied by the FIDS migrations from the catalog's FIDS.TimeZone setting.
    public const string TimeZone = "Display.TimeZone";

    // JSON object tone name -> CSS colour ("ok", "info", "warn", "alert", "muted"). Tones not in it keep their default.
    public const string RemarkColors = "Display.RemarkColors";

    // The language of the screens that do not name one: the code of a ScreenLanguage. English when not set.
    public const string DefaultLanguage = "Display.Language";

    // JSON of LanguageRotation: whether the screens change language by themselves. Off when not set.
    public const string LanguageRotation = "Display.LanguageRotation";

    // Seconds each airport of a multi-airport route stays on a screen (RouteRotation). 3 when not set.
    public const string RouteRotationSeconds = "Display.RouteRotationSeconds";

    // JSON array of the built-in languages and texts ("ar", "ar/COL_TIME") already seeded, so a seeding run never brings
    // back what an admin removed.
    public const string SeededTexts = "Display.SeededTexts";
}
