using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Services;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Tenancy;

// ClientApp.Secret holds a PBKDF2 hash (IPasswordHasherService), checked like a user password.
public sealed class ClientAppManager(
    IDbContextFactory<TenantDbContext> contextFactory, IPasswordHasherService hasher, TimeProvider clock) : IClientAppManager
{
    public async Task<bool> VerifyAsync(string tenantId, string clientId, string clientSecret, CancellationToken ct)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var clientApp = await db.ClientAppSet.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Name == clientId && c.TenantId == tenantId, ct);
        if (clientApp is null)
            return false;

        var now = clock.GetUtcNow();
        if (now < clientApp.BeginDateTime || (clientApp.EndDateTime is { } endDateTime && now > endDateTime))
            return false;

        return hasher.Verify(clientSecret, clientApp.Secret);
    }
}
