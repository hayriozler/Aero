using Aero.Shared.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Application.Services;

public sealed class RefreshTokenRevoker(IDataStoreContext db) : IRefreshTokenRevoker
{
    public async Task<int> RevokeAllAsync(int userId, CancellationToken ct)
    {
        var active = await db.RefreshTokenSet
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var token in active)
            token.Revoke();

        return active.Count;
    }
}
