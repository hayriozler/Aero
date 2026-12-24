using Aero.Fids.Domain.Identities;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Fids.Migrations.Seeders;

// FIDS has its own, separate Identity — this only ever creates the one Admin account.
internal sealed partial class FidsIdentitySeeder(
    FidsDbContext db, IPasswordHasherService passwordHasher, IOptions<SeedOptions> opts, ILogger<FidsIdentitySeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct)
    {
        // Permissions come first and are idempotent, so existing tenants get them on the next run.
        if (!await db.RoleSet.AnyAsync(r => r.Id == FidsRoles.Admin, ct))
        {
            db.RoleSet.Add(Role.Create(FidsRoles.Admin));
            await db.SaveChangesAsync(ct);
        }

        var knownCodes = await db.PermissionSet.Select(p => p.Code).ToHashSetAsync(ct);
        db.PermissionSet.AddRange(Permissions.All.Where(p => !knownCodes.Contains(p.Code))
            .Select(p => Permission.Create(p.Code, p.Description)));
        await db.SaveChangesAsync(ct);

        var granted = await db.RolePermissionSet.Where(rp => rp.RoleName == FidsRoles.Admin)
            .Select(rp => rp.PermissionCode).ToHashSetAsync(ct);
        db.RolePermissionSet.AddRange(Permissions.All.Where(p => !granted.Contains(p.Code))
            .Select(p => RolePermission.Create(FidsRoles.Admin, p.Code)));
        await db.SaveChangesAsync(ct);

        await PermissionCodeMigrator.ReplaceAsync(db, Permissions.Replaced, ct);

        var options = opts.Value;
        if (string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            LogPasswordNotConfigured(logger, options.AdminUsername);
            return;
        }

        if (await db.UserSet.AnyAsync(u => u.Username == options.AdminUsername, ct))
            return;

        var user = User.Create(options.AdminUsername, passwordHasher.Hash(options.AdminPassword), options.AdminRealName);
        user.AssignRole(FidsRoles.Admin);
        db.UserSet.Add(user);
        await db.SaveChangesAsync(ct);
        LogUserCreated(logger, options.AdminUsername);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed password for '{Username}' is not configured. Skipping FIDS admin seed.")]
    private static partial void LogPasswordNotConfigured(ILogger logger, string username);

    [LoggerMessage(Level = LogLevel.Information, Message = "FIDS admin user '{Username}' created.")]
    private static partial void LogUserCreated(ILogger logger, string username);
}
