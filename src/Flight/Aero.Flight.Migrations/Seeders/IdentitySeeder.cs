using Aero.Flight.Domain.Identity;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Flight.Migrations.Seeders;

internal sealed partial class IdentitySeeder(
    AeroFlightDbContext db,
    PasswordHasherService passwordHasher,
    IOptions<SeedOptions> opts,
    ILogger<IdentitySeeder> logger)
{
    private static readonly (string Code, string Description)[] _allPermissions = [.. Permissions.All, .. FlightPermissions.All];

    private static readonly IReadOnlyDictionary<string, string[]> _replacedCodes =
        Permissions.Replaced.Concat(FlightPermissions.Replaced).ToDictionary(p => p.Key, p => p.Value);

    public async Task SeedAsync(CancellationToken ct)
    {
        var options = opts.Value;

        var adminRole = await EnsureRoleAsync("Admin", "Full system access — all operations permitted", ct);
        var viewAllRole = await EnsureRoleAsync("ViewAll", "Read access to all resources", ct);
        var writeRole = await EnsureRoleAsync("WriteMetadata", "Create and update Metadata data", ct);
        var fidsServiceRole = await EnsureRoleAsync("FidsService", "Aero.Fids' own client-credentials principal — flight and metadata read access only", ct);
        var scannerServiceRole = await EnsureRoleAsync("ScannerService", "Aero.Scanner's own client-credentials principal — flight and metadata read access only", ct);

        await EnsurePermissionCatalogAsync(ct);
        await PermissionCodeMigrator.ReplaceAsync(db, _replacedCodes, ct);
        await AssignPermissionsAsync(adminRole, _allPermissions.Select(p => p.Code), ct);
        await AssignPermissionsAsync(viewAllRole, [FlightPermissions.MetadataView, FlightPermissions.FlightView, FlightPermissions.SeasonalFlightScheduleView, FlightPermissions.RuleView], ct);
        await AssignPermissionsAsync(writeRole, [FlightPermissions.MetadataView, FlightPermissions.MetadataCreate, FlightPermissions.MetadataUpdate], ct);
        await AssignPermissionsAsync(fidsServiceRole, [FlightPermissions.FlightView, FlightPermissions.MetadataView], ct);
        await AssignPermissionsAsync(scannerServiceRole, [FlightPermissions.FlightView, FlightPermissions.MetadataView], ct);

        await SeedDemoUserAsync(options.AdminUsername, options.AdminPassword, options.AdminRealName, [adminRole], ct);
        await SeedDemoUserAsync(options.NormalUsername, options.NormalPassword, options.NormalRealName, [viewAllRole, writeRole], ct);
        await SeedDemoUserAsync(options.ReadOnlyUsername, options.ReadOnlyPassword, options.ReadOnlyRealName, [viewAllRole], ct);
    }

    private async Task SeedDemoUserAsync(
        string username, string password, string? realName, IReadOnlyList<string> roles, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            LogPasswordNotConfigured(logger, username);
            return;
        }

        var userId = await EnsureUserAsync(username, password, realName, ct);
        foreach (var role in roles)
            await EnsureUserRoleAsync(userId, role, username, ct);
    }

    private async Task<string> EnsureRoleAsync(string name, string? description, CancellationToken ct)
    {
        var existing = await db.RoleSet.FirstOrDefaultAsync(r => r.Id == name, ct);
        if (existing is not null)
            return existing.Id;

        var role = Role.Create(name, description);
        db.RoleSet.Add(role);
        await db.SaveChangesAsync(ct);
        LogRoleCreated(logger, name);
        return role.Id;
    }

    private async Task<int> EnsureUserAsync(string username, string password, string? realName, CancellationToken ct)
    {
        var existing = await db.UserSet.FirstOrDefaultAsync(u => u.Username == username, ct);
        if (existing is not null)
            return existing.Id;

        var user = User.Create(username, passwordHasher.Hash(password), realName);
        db.UserSet.Add(user);
        await db.SaveChangesAsync(ct);
        LogUserCreated(logger, username, user.Id);
        return user.Id;
    }

    private async Task EnsureUserRoleAsync(int userId, string roleName, string username, CancellationToken ct)
    {
        var exists = await db.UserRoleSet.AnyAsync(ur => ur.UserId == userId && ur.RoleName == roleName, ct);
        if (exists) return;

        db.UserRoleSet.Add(UserRole.Create(userId, roleName));
        await db.SaveChangesAsync(ct);
        LogRoleAssigned(logger, username);
    }

    private async Task EnsurePermissionCatalogAsync(CancellationToken ct)
    {
        var existing = await db.PermissionSet.Select(p => p.Code).ToHashSetAsync(ct);
        var toAdd = _allPermissions.Where(p => !existing.Contains(p.Code))
            .Select(p => Permission.Create(p.Code, p.Description)).ToList();
        if (toAdd.Count == 0) return;

        db.PermissionSet.AddRange(toAdd);
        await db.SaveChangesAsync(ct);
    }

    private async Task AssignPermissionsAsync(string roleName, IEnumerable<string> permissionCodes, CancellationToken ct)
    {
        var existing = await db.RolePermissionSet.Where(rp => rp.RoleName == roleName)
            .Select(rp => rp.PermissionCode).ToHashSetAsync(ct);
        var toAdd = permissionCodes.Where(c => !existing.Contains(c))
            .Select(c => RolePermission.Create(roleName, c)).ToList();
        if (toAdd.Count == 0) return;

        db.RolePermissionSet.AddRange(toAdd);
        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed password for '{Username}' is not configured. Skipping user seed.")]
    private static partial void LogPasswordNotConfigured(ILogger logger, string username);

    [LoggerMessage(Level = LogLevel.Information, Message = "Role '{Name}' created.")]
    private static partial void LogRoleCreated(ILogger logger, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "User '{Username}' created with id {Id}.")]
    private static partial void LogUserCreated(ILogger logger, string username, int id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Role assigned to '{Username}'.")]
    private static partial void LogRoleAssigned(ILogger logger, string username);
}
