using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Flight.Migrations.Seeders;

internal sealed partial class AeroConfigSeeder(AeroFlightDbContext db, ITenantContext tenant, ILogger<AeroConfigSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct)
    {
        await EnsureAsync("Flights.DefaultPageSize", "200", "int", ct);
        await EnsureAsync("Flights.DefaultRangeDays", "1", "int", ct);
        await EnsureAsync("Flights.MaxRangeDays", "31", "int", ct);

        // How long the Business Rules Engine caches the enabled-rules list per tenant before
        // re-reading it — rules change rarely, so this avoids a DB round trip on every flight
        // create/update/delete. 0 disables caching (always read fresh). See RuleEngine.
        await EnsureAsync("Rules.CacheSeconds", "30", "int", ct);
        await EnsureAsync("Resources.StatusCacheSeconds", "30", "int", ct);

        // Airport-level display settings — editable per tenant, unlike the Tenant catalog row
        // (which only platform admins can reach and also holds the DB connection string).
        // Copied from the tenant catalog (FLIGHT.TimeZone) on every run; edit it there, not here.
        await SyncTenantTimeZoneAsync(ct);
        await EnsureAsync("Display.DateFormat", "dd/MM/yyyy", "string", ct);
        await EnsureAsync("Display.TimeFormat", "HH:mm", "string", ct);
        // Plan/Actual columns in the flight detail Resources grids (Gates/Belts/Counters/Park
        // Position) are dense and don't need the year — a shorter, dedicated format from Display.DateFormat.
        await EnsureAsync("Resources.Grid.DateFormat", "dd.MM", "string", ct);
        // Duration/Offset applied by the business rules engine's RequiredGates/RequiredBelts/
        // RequiredCounters actions when auto-creating placeholder resources: the window opens
        // DefaultOffsetMinutes before the flight's own Sta/Std and stays open for
        // DefaultDurationMinutes. Status is not configured here — every resource-creation path
        // (this one included) gets its default status from IResourceDefaultStatusResolver, which
        // reads whichever code each kind's own status table (GateStatus/CounterStatus/
        // ArrivalBeltStatus/DepartureBeltStatus — see ResourceSeeder's *_statuses.csv) flags
        // IsDefault, so there's exactly one place that decides it. Gate is split by leg like belts —
        // ResourceTimeline.razor's unified gate browser (not leg-specific) still falls back to a
        // generic "gate" kind in FlightResourceEndpoints, mapped to the arrival figures below.
        await EnsureAsync("Resources.ArrivalGate.DefaultDurationMinutes", "60", "int", ct);
        await EnsureAsync("Resources.ArrivalGate.DefaultOffsetMinutes", "15", "int", ct);
        await EnsureAsync("Resources.DepartureGate.DefaultDurationMinutes", "25", "int", ct);
        await EnsureAsync("Resources.DepartureGate.DefaultOffsetMinutes", "5", "int", ct);
        await EnsureAsync("Resources.ArrivalBelt.DefaultDurationMinutes", "45", "int", ct);
        await EnsureAsync("Resources.ArrivalBelt.DefaultOffsetMinutes", "15", "int", ct);
        await EnsureAsync("Resources.DepartureBelt.DefaultDurationMinutes", "140", "int", ct);
        await EnsureAsync("Resources.DepartureBelt.DefaultOffsetMinutes", "20", "int", ct);
        await EnsureAsync("Resources.Counter.DefaultDurationMinutes", "120", "int", ct);
        await EnsureAsync("Resources.Counter.DefaultOffsetMinutes", "30", "int", ct);
        await EnsureAsync("Resources.ParkPosition.DefaultDurationMinutes", "120", "int", ct);
        await EnsureAsync("Resources.ParkPosition.DefaultOffsetMinutes", "15", "int", ct);

        // When a flight's status reaches StatusCode below, every gate/belt/counter allocation it
        // still has open is auto-closed (status set to that resource kind's own IsCloseValue status,
        // EndActual stamped now) — see ResourceAutoCloseService. "COM" (Completed) is the seeded
        // flight status meaning the flight has departed/arrived and its operation is fully done.
        await EnsureAsync("Resources.AutoCloseOnCompletion.Enabled", "true", "bool", ct);
        await EnsureAsync("Resources.AutoCloseOnCompletion.StatusCode", "COM", "string", ct);

        // Flight status chip color in the UI — key is FlightStatus.Color.{code}, value is a MudBlazor
        // Color name. FlightStatus.Color.Default is the fallback for any status code not listed here.
        await EnsureAsync("FlightStatus.Color.CNL", "Error", "color", ct);
        await EnsureAsync("FlightStatus.Color.DIV", "Error", "color", ct);
        await EnsureAsync("FlightStatus.Color.EST", "Warning", "color", ct);
        await EnsureAsync("FlightStatus.Color.AIR", "Info", "color", ct);
        await EnsureAsync("FlightStatus.Color.LND", "Info", "color", ct);
        await EnsureAsync("FlightStatus.Color.ONB", "Info", "color", ct);
        await EnsureAsync("FlightStatus.Color.OFB", "Info", "color", ct);
        await EnsureAsync("FlightStatus.Color.Default", "Success", "color", ct);

        // Gantt bar colors by state; every other status (Available, Assigned, ...) and the stands use the neutral one.
        await EnsureAsync("Gantt.Resource.OpenColor", "#16a34a", "color", ct);
        await EnsureAsync("Gantt.Resource.ClosedColor", "#dc2626", "color", ct);
        await EnsureAsync("Gantt.Resource.OtherColor", "#64748b", "color", ct);
    }

    private async Task SyncTenantTimeZoneAsync(CancellationToken ct)
    {
        const string name = "Display.TimeZone";
        var timeZone = tenant.GetSettingValue(TenantInterfaceSettingConst.FlightTimeZoneKey);
        if (string.IsNullOrWhiteSpace(timeZone))
        {
            LogNoTenantTimeZone(logger, tenant.TenantId, TenantInterfaceSettingConst.FlightTimeZoneKey);
            await EnsureAsync(name, "UTC", "string", ct);
            return;
        }

        var current = await db.AeroConfigurationSet.FirstOrDefaultAsync(c => c.ConfigurationName == name, ct);
        if (current is null)
            db.AeroConfigurationSet.Add(AeroConfiguration.Create(name, timeZone, "string", isUpdateable: false));
        else if (current.Value != timeZone)
            current.UpdateValue(timeZone);
        else
            return;

        await db.SaveChangesAsync(ct);
        LogTimeZone(logger, timeZone);
    }

    private async Task EnsureAsync(string configurationName, string value, string configType, CancellationToken ct)
    {
        var exists = await db.AeroConfigurationSet.AnyAsync(c => c.ConfigurationName == configurationName, ct);
        if (exists) return;

        db.AeroConfigurationSet.Add(AeroConfiguration.Create(configurationName, value, configType));
        await db.SaveChangesAsync(ct);
        LogCreated(logger, configurationName);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Aero configuration '{ConfigurationName}' created.")]
    private static partial void LogCreated(ILogger logger, string configurationName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Aero configuration 'Display.TimeZone' set to the tenant's time zone {TimeZone}.")]
    private static partial void LogTimeZone(ILogger logger, string timeZone);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tenant {TenantId} has no {Key} setting; Display.TimeZone is left as it is, or UTC.")]
    private static partial void LogNoTenantTimeZone(ILogger logger, string tenantId, string key);
}
