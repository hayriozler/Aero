using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Containers;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;

namespace Aero.Scanner.Migrations;

public class DataSeedService(
    AeroScanDataContext dataContext,
    IPasswordHasherService passwordHasher,
    IConfiguration configuration,
    ILogger<DataSeedService> logger)
{
    public async Task SeedAsync()
    {
        // The schema is created by Aero.Scanner.Migrations, which must run first.
        // Roles (Shared identity model)
        var allRoles = new[]
        {
            (SystemDefinedRoles.Admin,         "System Administrator"),
            (SystemDefinedRoles.RamSupervisor, "Supervisor"),
            (SystemDefinedRoles.BaggageAgent,  "Baggage Agent"),
        };

        var existingRoleNames = await dataContext.RoleSet.Select(r => r.Id).ToHashSetAsync();
        foreach (var (name, description) in allRoles)
        {
            if (!existingRoleNames.Contains(name))
                dataContext.RoleSet.Add(Role.Create(name, description));
        }
        await dataContext.SaveChangesAsync();

        // Permissions: the Shared permission codes. The admin role gets all of them, supervisors can manage users.
        var existingPermissionCodes = await dataContext.PermissionSet.Select(p => p.Code).ToHashSetAsync();
        foreach (var (code, description) in Permissions.All)
        {
            if (!existingPermissionCodes.Contains(code))
                dataContext.PermissionSet.Add(Permission.Create(code, description));
        }
        await dataContext.SaveChangesAsync();

        await PermissionCodeMigrator.ReplaceAsync(dataContext, Permissions.Replaced, default);

        var granted = (await dataContext.RolePermissionSet
            .Select(rp => new { rp.RoleName, rp.PermissionCode }).ToListAsync())
            .Select(rp => (rp.RoleName, rp.PermissionCode)).ToHashSet();
        foreach (var (code, _) in Permissions.All)
        {
            if (!granted.Contains((SystemDefinedRoles.Admin, code)))
                dataContext.RolePermissionSet.Add(RolePermission.Create(SystemDefinedRoles.Admin, code));
        }
        foreach (var code in new[] { Permissions.UserView, Permissions.UserCreate, Permissions.UserUpdate, Permissions.UserDelete })
            if (!granted.Contains((SystemDefinedRoles.RamSupervisor, code)))
                dataContext.RolePermissionSet.Add(RolePermission.Create(SystemDefinedRoles.RamSupervisor, code));
        await dataContext.SaveChangesAsync();

        if (!await dataContext.CompanySet.AnyAsync())
        {
            dataContext.CompanySet.Add(Company.Create("APT", "Airport Operator", CompanyType.AirportOperator));
            dataContext.CompanySet.Add(Company.Create("Celebi", "Çelebi", CompanyType.HandlingAgent));
            dataContext.CompanySet.Add(Company.Create("Tgs", "Turkish Ground Services", CompanyType.HandlingAgent));
            dataContext.CompanySet.Add(Company.Create("Havas", "Havaş A.ş", CompanyType.HandlingAgent));
            await dataContext.SaveChangesAsync();
        }

        await SeedInitialUsersAsync();

        if (!await dataContext.ContainerTypeSet.AnyAsync())
        {
            dataContext.ContainerTypeSet.AddRange(
            [
                ContainerType.Create("F", "FIRST", false, false),
                ContainerType.Create("L", "LOCAL", false, false),
                ContainerType.Create("M", "MIXED", false, true),
                ContainerType.Create("N", "NIL", false, false),
                ContainerType.Create("P", "PRIORITY", false, false),
                ContainerType.Create("S", "SORT", false, false),
                ContainerType.Create("T", "TRANSFER", false, false)
             ]
            );
            await dataContext.SaveChangesAsync();
        }

        if (!await dataContext.ContainerTypeClassSet.AnyAsync())
        {
            dataContext.ContainerTypeClassSet.AddRange(
                ContainerTypeClass.Create("F", "F"),
                ContainerTypeClass.Create("L", "F"),
                ContainerTypeClass.Create("L", "C"),
                ContainerTypeClass.Create("L", "Y"),
                ContainerTypeClass.Create("M", "L"),
                ContainerTypeClass.Create("M", "T"),
                ContainerTypeClass.Create("N", ""),
                ContainerTypeClass.Create("P", "F"),
                ContainerTypeClass.Create("P", "C"),
                ContainerTypeClass.Create("P", "J"),
                ContainerTypeClass.Create("S", "F"),
                ContainerTypeClass.Create("S", "C"),
                ContainerTypeClass.Create("S", "Y"),
                ContainerTypeClass.Create("T", "F"),
                ContainerTypeClass.Create("T", "C"),
                ContainerTypeClass.Create("T", "Y")
            );
            await dataContext.SaveChangesAsync();
        }

        if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == "AIRPORT_CODE") is null)
        {
            dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create("AIRPORT_CODE", "AYT"));
        }
        if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == "SOURCE_INDICATOR") is null)
        {
            dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create("SOURCE_INDICATOR", "L"));
        }
        if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == "VERSION") is null)
        {
            dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create("VERSION", "1"));
        }
        if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == "CONTAINER_STATUS.OPEN") is null)
        {
            dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create("CONTAINER_STATUS.OPEN", "O", "Open"));
        }
        if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == "CONTAINER_STATUS.CLOSE") is null)
        {
            dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create("CONTAINER_STATUS.CLOSE", "C", "Close"));
        }

        // Password the handheld asks for before it closes the app. Stored as a hash (the operator changes it by writing the
        // ExitPassword setting). Seed:ExitPassword sets it; otherwise a random one is generated and logged once.
        if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == ScannerSettingKeys.ExitPassword) is null)
        {
            var exitPassword = configuration["Seed:ExitPassword"];
            if (string.IsNullOrWhiteSpace(exitPassword))
            {
                exitPassword = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                logger.LogWarning("Generated the handheld ExitPassword: {ExitPassword} (shown once; change it in the ExitPassword setting)", exitPassword);
            }
            dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create(
                ScannerSettingKeys.ExitPassword, passwordHasher.Hash(exitPassword), "Handheld exit password (stored hashed)"));
        }

        // Force load reasons the handheld offers; the airport operator edits this list in the system configuration.
        // Key is FORCE_REASON.<code> (25 characters at most), Value the code, Description the text shown to the operator.
        foreach (var (code, text) in new[]
        {
            ("AUTHORITY", "Authority to load missing"),
            ("TAGDAMAGED", "Bag tag damaged"),
            ("LATE", "Late bag, flight closing"),
            ("SECURITY", "Security cleared manually"),
            ("OTHER", "Other")
        })
        {
            var key = "FORCE_REASON." + code;
            if (await dataContext.SystemConfigurationSet.FirstOrDefaultAsync(p => p.Key == key) is null)
            {
                dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create(key, code, text));
            }
        }
        await dataContext.SaveChangesAsync();

        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "CheckIn" && p.SourceResourceStatus == "Open") is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.CheckIn, "Open", ResourceStatusCodes.Open));
        }
        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "CheckIn" && p.SourceResourceStatus == "Close") is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.CheckIn, "Close", ResourceStatusCodes.Closed));
        }

        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "Gate" && (p.SourceResourceStatus == "Open" || p.SourceResourceStatus == "Boarding")) is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.Gate, "Open", ResourceStatusCodes.Open));
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.Gate, "Boarding", ResourceStatusCodes.Open));
        }
        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "Gate" && (p.SourceResourceStatus == "Open" || p.SourceResourceStatus == "Deboarding")) is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.Gate, "Close", ResourceStatusCodes.Closed));
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.Gate, "Deboarding", ResourceStatusCodes.Closed));
        }
        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "Carousel" && p.SourceResourceStatus == "Open") is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create(ResourceNames.Carousel, "Open", ResourceStatusCodes.Open));
        }
        await dataContext.SaveChangesAsync();

        await SeedFlightStatusMapsAsync();
    }

    // The status codes of Aero Flight (flight_status.csv) and what they mean for a Scanner flight. Only rows that are
    // missing are added, so a mapping an operator changed on the Flight Status Maps page stays as it is.
    private static readonly (string Direction, string Source, string Target)[] _flightStatusMaps =
    [
        ("Departure", "SKD", nameof(DepartureFlightStatus.Scheduled)),
        ("Departure", "OFB", nameof(DepartureFlightStatus.Departed)),
        ("Departure", "AIR", nameof(DepartureFlightStatus.Departed)),
        ("Departure", "COM", nameof(DepartureFlightStatus.Departed)),
        ("Departure", "INV", nameof(DepartureFlightStatus.Completed)),
        ("Departure", "CNL", nameof(DepartureFlightStatus.Cancelled)),
        ("Arrival", "SKD", nameof(ArrivalFlightStatus.Scheduled)),
        ("Arrival", "EST", nameof(ArrivalFlightStatus.Estimated)),
        ("Arrival", "LND", nameof(ArrivalFlightStatus.Landed)),
        ("Arrival", "ONB", nameof(ArrivalFlightStatus.Arrived)),
        ("Arrival", "COM", nameof(ArrivalFlightStatus.Arrived)),
        ("Arrival", "INV", nameof(ArrivalFlightStatus.Completed)),
        ("Arrival", "CNL", nameof(ArrivalFlightStatus.Cancelled)),
        ("Arrival", "DIV", nameof(ArrivalFlightStatus.Diverted)),
    ];

    private static readonly Dictionary<string, string> _renamedFlightStatuses = new()
    {
        ["BIL"] = "INV",
        ["OCC"] = "COM",
        ["OFF"] = "AIR",
        ["TMO"] = "EST",
        ["TD"] = "LND",
        ["XLD"] = "CNL",
    };

    private async Task SeedFlightStatusMapsAsync()
    {
        // The flight status codes were renamed (flight_status.csv). A map on an old code moves to the new code with the
        // target the operator chose; when the new code already has a map, that one stays and the old one goes (OCC was a
        // copy of COM). The source status is part of the key, so the row is replaced.
        var rows = await dataContext.FlightStatusMapSet.ToListAsync();
        foreach (var old in rows)
        {
            if (!_renamedFlightStatuses.TryGetValue(old.SourceStatus, out var newCode))
                continue;

            dataContext.FlightStatusMapSet.Remove(old);
            if (!rows.Any(m => m.Direction == old.Direction && m.SourceStatus == newCode))
                dataContext.FlightStatusMapSet.Add(FlightStatusMap.Create(old.Direction, newCode, old.TargetStatus));
        }
        await dataContext.SaveChangesAsync();

        var existing = (await dataContext.FlightStatusMapSet.Select(m => new { m.Direction, m.SourceStatus }).ToListAsync())
            .Select(m => (m.Direction, m.SourceStatus)).ToHashSet();
        foreach (var (direction, source, target) in _flightStatusMaps)
        {
            if (!existing.Contains((direction, source)))
                dataContext.FlightStatusMapSet.Add(FlightStatusMap.Create(direction, source, target));
        }

        // INV (the whole process is over) was first seeded as Departed/Arrived; it now has its own status.
        var billing = await dataContext.FlightStatusMapSet
            .Where(m => m.SourceStatus == "INV" && (m.TargetStatus == nameof(DepartureFlightStatus.Departed) || m.TargetStatus == nameof(ArrivalFlightStatus.Arrived)))
            .ToListAsync();
        foreach (var map in billing)
            map.Update(nameof(DepartureFlightStatus.Completed));

        await dataContext.SaveChangesAsync();
    }

    // Initial accounts are only created when Seed:AdminPassword is configured. The AppHost passes it as Seed__AdminPassword;
    // user secrets work too. There is no password in source.
    private async Task SeedInitialUsersAsync()
    {
        var initialPassword = configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(initialPassword))
        {
            logger.LogInformation("Seed:AdminPassword is not configured; no initial users were created.");
            return;
        }



        var airport = await dataContext.CompanySet.FirstAsync(c => c.Type == CompanyType.AirportOperator);
        var celebi = await dataContext.CompanySet.FirstAsync(c => c.Code == "CELEBI");
        var tgs = await dataContext.CompanySet.FirstAsync(c => c.Code == "TGS");

        var accounts = new[]
        {
            ("admin", "System Administrator", airport.Code, SystemDefinedRoles.Admin),
            ("ramCelebiSuperVisor", "Çelebi Ram Supervisor", celebi.Code, SystemDefinedRoles.RamSupervisor),
            ("ramTgsSuperVisor", "Tgs Ram Supervisor", tgs.Code, SystemDefinedRoles.RamSupervisor),
            ("agentCelebi", "Celebi Agent", celebi.Code, SystemDefinedRoles.BaggageAgent),
            ("agentTgs", "Tgs Agent", tgs.Code, SystemDefinedRoles.BaggageAgent)
        };

        foreach (var (username, displayName, companyCode, role) in accounts)
        {
            if (await dataContext.UserSet.AnyAsync(a => a.Username == username))
                continue;
            var user = User.Create(username, passwordHasher.Hash(initialPassword), displayName);
            user.AssignRole(role);
            dataContext.UserSet.Add(user);
            await dataContext.SaveChangesAsync();

            dataContext.UserProfileSet.Add(ScannerUserProfile.Create(user.Id, companyCode, displayName));
            await dataContext.SaveChangesAsync();
        }

        await SeedHandheldTerminalsAsync();
        await SeedDeviceKeyAsync();
    }

    // Test handhelds, assigned to every handling company so each company's agents can be tried on their own devices.
    // Device ids are HHT-{COMPANY}-NN; HhtName in Aero.Scanner.Mobile/appsettings.json must be one of them.
    private async Task SeedHandheldTerminalsAsync()
    {
        const int perCompany = 3;

        var handlingCompanies = await dataContext.CompanySet
            .Where(c => c.Type == CompanyType.HandlingAgent)
            .OrderBy(c => c.Code)
            .Select(c => new { c.Code, c.Name })
            .ToListAsync();

        foreach (var company in handlingCompanies)
        {
            for (var n = 1; n <= perCompany; n++)
            {
                var deviceId = $"HHT-{company.Code}-{n:00}";
                if (await dataContext.HandheldTerminalSet.AnyAsync(h => h.DeviceId == deviceId))
                    continue;

                var hht = HandheldTerminal.Create(deviceId, $"{company.Name} HHT {n}", null, "Android emulator");
                hht.AssignToCompany(company.Code);
                dataContext.HandheldTerminalSet.Add(hht);
            }
        }

        await dataContext.SaveChangesAsync();

    }

    // One key for all handhelds of the tenant, stored hashed in the DeviceKey setting. Seed:DeviceKey sets it
    // (AppHost passes the key of the mobile app's appsettings.device.local.json); otherwise a random one is generated
    // and logged once. Change it by writing the DeviceKey setting through the system configuration API.
    private async Task SeedDeviceKeyAsync()
    {
        if (await dataContext.SystemConfigurationSet.AnyAsync(s => s.Key == ScannerSettingKeys.DeviceKey))
            return;

        var key = configuration["Seed:DeviceKey"];
        if (string.IsNullOrWhiteSpace(key))
        {
            key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            logger.LogWarning("Generated the handheld DeviceKey: {DeviceKey} (shown once; put it in appsettings.device.local.json)", key);
        }
        dataContext.SystemConfigurationSet.Add(SystemConfiguration.Create(
            ScannerSettingKeys.DeviceKey, passwordHasher.Hash(key), "Key of all handhelds of the tenant (stored hashed)"));
        await dataContext.SaveChangesAsync();
    }
}
