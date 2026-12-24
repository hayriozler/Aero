using Aero.Shared.Application.Persistence;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Services;

public static class PermissionCodeMigrator
{
    // The new codes must already be in the permission table; a role that held an old code gets the codes that replace it.
    public static async Task ReplaceAsync(IDataStoreContext db, IReadOnlyDictionary<string, string[]> replaced, CancellationToken ct)
    {
        var oldCodes = replaced.Keys.ToList();
        var stale = await db.RolePermissionSet.Where(rp => oldCodes.Contains(rp.PermissionCode)).ToListAsync(ct);
        var known = await db.PermissionSet.Select(p => p.Code).ToHashSetAsync(ct);
        var held = (await db.RolePermissionSet.Select(rp => new { rp.RoleName, rp.PermissionCode }).ToListAsync(ct))
            .Select(rp => (rp.RoleName, rp.PermissionCode)).ToHashSet();

        foreach (var rp in stale)
            foreach (var code in replaced[rp.PermissionCode].Where(known.Contains))
                if (held.Add((rp.RoleName, code)))
                    db.RolePermissionSet.Add(RolePermission.Create(rp.RoleName, code));

        db.RolePermissionSet.RemoveRange(stale);
        db.PermissionSet.RemoveRange(await db.PermissionSet.Where(p => oldCodes.Contains(p.Code)).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}
