using Aero.Scanner.Infrastructure;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Containers;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Scanner.Domain.Enums;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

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

        var granted = (await dataContext.RolePermissionSet
            .Select(rp => new { rp.RoleName, rp.PermissionCode }).ToListAsync())
            .Select(rp => (rp.RoleName, rp.PermissionCode)).ToHashSet();
        foreach (var (code, _) in Permissions.All)
        {
            if (!granted.Contains((SystemDefinedRoles.Admin, code)))
                dataContext.RolePermissionSet.Add(RolePermission.Create(SystemDefinedRoles.Admin, code));
        }
        if (!granted.Contains((SystemDefinedRoles.RamSupervisor, Permissions.UserManage)))
            dataContext.RolePermissionSet.Add(RolePermission.Create(SystemDefinedRoles.RamSupervisor, Permissions.UserManage));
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
        await dataContext.SaveChangesAsync();

        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "CheckIn" && p.SourceResourceStatus == "Open") is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("CheckIn", "Open", "O"));
        }
        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "CheckIn" && p.SourceResourceStatus == "Close") is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("CheckIn", "Close", "C"));
        }

        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "Gate" && (p.SourceResourceStatus == "Open" || p.SourceResourceStatus == "Boarding")) is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("Gate", "Open", "O"));
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("Gate", "Boarding", "O"));
        }
        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "Gate" && (p.SourceResourceStatus == "Open" || p.SourceResourceStatus == "Deboarding")) is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("Gate", "Close", "C"));
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("Gate", "Deboarding", "C"));
        }
        if (await dataContext.ResourceStatusMapSet.FirstOrDefaultAsync(p => p.SourceResourceName == "Carousel" && p.SourceResourceStatus == "Open") is null)
        {
            dataContext.ResourceStatusMapSet.Add(ResourceStatusMap.Create("Carousel", "Open", "O"));
        }
        await dataContext.SaveChangesAsync();
    }

    // Initial accounts are only created when Seed:InitialPassword is configured (appsettings.Development.json, user
    // secrets or environment variables). There is no password in source for non-development environments.
    private async Task SeedInitialUsersAsync()
    {
        var initialPassword = configuration["Seed:InitialPassword"];
        if (string.IsNullOrWhiteSpace(initialPassword))
        {
            logger.LogInformation("Seed:InitialPassword is not configured; no initial users were created.");
            return;
        }

        if (await dataContext.UserSet.AnyAsync())
            return;

        var airport = await dataContext.CompanySet.FirstAsync(c => c.Type == CompanyType.AirportOperator);
        var celebi = await dataContext.CompanySet.FirstAsync(c => c.Code == "CELEBI");
        var tgs = await dataContext.CompanySet.FirstAsync(c => c.Code == "TGS");

        var accounts = new[]
        {
            ("admin", "System Administrator", airport.Code, SystemDefinedRoles.Admin),
            ("ramCelebiSuperVisor", "Çelebi Ram Supervisor", celebi.Code, SystemDefinedRoles.RamSupervisor),
            ("ramTgsSuperVisor", "Tgs Ram Supervisor", tgs.Code, SystemDefinedRoles.RamSupervisor),
        };

        foreach (var (username, displayName, companyCode, role) in accounts)
        {
            var user = User.Create(username, passwordHasher.Hash(initialPassword), displayName);
            user.AssignRole(role);
            dataContext.UserSet.Add(user);
            await dataContext.SaveChangesAsync();

            dataContext.UserProfileSet.Add(ScannerUserProfile.Create(user.Id, companyCode, displayName));
            await dataContext.SaveChangesAsync();
        }
    }
}
