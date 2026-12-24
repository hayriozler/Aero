namespace Aero.Flight.Domain.Identity;

public static class FlightPermissions
{
    public const string MetadataView = "Metadata.view";
    public const string MetadataCreate = "Metadata.create";
    public const string MetadataUpdate = "Metadata.update";
    public const string MetadataDelete = "Metadata.delete";
    public const string FlightView = "flight.view";
    public const string FlightCreate = "flight.create";
    public const string FlightUpdate = "flight.update";
    public const string FlightDelete = "flight.delete";
    public const string SeasonalFlightScheduleView = "seasonalflightschedule.view";
    public const string SeasonalFlightScheduleCreate = "seasonalflightschedule.create";
    public const string SeasonalFlightScheduleUpdate = "seasonalflightschedule.update";
    public const string SeasonalFlightScheduleDelete = "seasonalflightschedule.delete";
    public const string RuleView = "rule.view";
    public const string RuleCreate = "rule.create";
    public const string RuleUpdate = "rule.update";
    public const string RuleDelete = "rule.delete";
    public const string SettingsView = "settings.view";
    public const string SettingsCreate = "settings.create";
    public const string SettingsUpdate = "settings.update";
    public const string SettingsDelete = "settings.delete";

    public static readonly IReadOnlyList<(string Code, string Description)> All =
    [
        (MetadataView, "View Metadata data"),
        (MetadataCreate, "Create Metadata data"),
        (MetadataUpdate, "Update Metadata data"),
        (MetadataDelete, "Delete Metadata data"),
        (FlightView, "View flights"),
        (FlightCreate, "Create flights and their details"),
        (FlightUpdate, "Update flights and their details"),
        (FlightDelete, "Delete flights and their details"),
        (SeasonalFlightScheduleView, "View seasonal flight schedules"),
        (SeasonalFlightScheduleCreate, "Create seasonal flight schedules"),
        (SeasonalFlightScheduleUpdate, "Update seasonal flight schedules"),
        (SeasonalFlightScheduleDelete, "Delete seasonal flight schedules"),
        (RuleView, "View rules"),
        (RuleCreate, "Create rules"),
        (RuleUpdate, "Update rules and switch them on or off"),
        (RuleDelete, "Delete rules"),
        (SettingsView, "View system settings"),
        (SettingsCreate, "Create system settings"),
        (SettingsUpdate, "Update system settings"),
        (SettingsDelete, "Delete system settings"),
    ];

    public static readonly IReadOnlyDictionary<string, string[]> Replaced = new Dictionary<string, string[]>
    {
        ["flight.write"] = [FlightCreate, FlightUpdate, FlightDelete],
        ["seasonalflightschedule.write"] = [SeasonalFlightScheduleCreate, SeasonalFlightScheduleUpdate, SeasonalFlightScheduleDelete],
        ["rule.manage"] = [RuleView, RuleCreate, RuleUpdate, RuleDelete],
        ["settings.manage"] = [SettingsView, SettingsCreate, SettingsUpdate, SettingsDelete],
    };
}
