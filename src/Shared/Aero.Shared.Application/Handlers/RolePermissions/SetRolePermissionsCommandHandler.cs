using Aero.Shared.Application.Commands.RolePermissions;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Contracts.Consts;
using Aero.Shared.Domain.Enums;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Application.Handlers.RolePermissions;

/// <summary>
/// Replaces the permissions of a role with the requested set. Nothing is changed unless every requested code
/// exists in the Permission table, so a typo cannot leave a role with a partial set. The table, not a fixed
/// list, decides what is valid because each host seeds its own permissions (for example flight.view).
/// </summary>
public sealed class SetRolePermissionsCommandHandler(IDataStoreContext db)
    : ICommandHandler<SetRolePermissionsCommand, SetRolePermissionsResult>
{
    public async Task<SetRolePermissionsResult> HandleAsync(SetRolePermissionsCommand command, CancellationToken ct)
    {
        var role = await db.Query<Role>().FirstOrDefaultAsync(r => r.Id == command.RoleName, ct);
        if (role is null)
            return new SetRolePermissionsResult(SetRolePermissionsStatus.RoleNotFound);

        if (string.Equals(role.Id, FixedRole.Admin, StringComparison.OrdinalIgnoreCase))
            return new SetRolePermissionsResult(SetRolePermissionsStatus.Protected);

        var known = await db.Query<Permission>().Select(p => p.Code).ToListAsync(ct);
        var canonical = known.ToDictionary(code => code, StringComparer.OrdinalIgnoreCase);

        var requested = command.PermissionCodes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var unknown = requested.Where(code => !canonical.ContainsKey(code)).ToList();
        if (unknown.Count > 0)
            return new SetRolePermissionsResult(SetRolePermissionsStatus.UnknownPermissions, unknown);

        // Change only the difference: removing and re-adding a row with the same key in one save makes EF throw.
        var wanted = requested.Select(code => canonical[code]).ToHashSet(StringComparer.Ordinal);
        var existing = await db.Query<RolePermission>().Where(rp => rp.RoleName == role.Id).ToListAsync(ct);

        foreach (var rp in existing.Where(rp => !wanted.Contains(rp.PermissionCode)))
            db.RemoveEntity(rp);

        var present = existing.Select(rp => rp.PermissionCode).ToHashSet(StringComparer.Ordinal);
        foreach (var code in wanted.Where(code => !present.Contains(code)))
            db.AddEntity(RolePermission.Create(role.Id, code));

        await db.SaveChangesAsync(ct);
        return new SetRolePermissionsResult(SetRolePermissionsStatus.Updated);
    }
}
