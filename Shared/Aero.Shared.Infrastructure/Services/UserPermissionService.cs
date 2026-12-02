using Aero.Shared.Application.Services;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Services;

public sealed class UserPermissionService(IDataStoreContext db) : IUserPermissionService
{
    public async Task<IReadOnlySet<string>> GetPermissionsAsync(IReadOnlyCollection<string> roleNames, CancellationToken ct)
    {
        if (roleNames.Count == 0)
            return new HashSet<string>();
        var codes = await (from rp in db.RolePermissionSet
                           join r in db.RoleSet on rp.RoleName equals r.Id
                           where roleNames.Contains(r.Id)
                           select rp.PermissionCode).Distinct()
                           .ToListAsync(ct);

        return codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
