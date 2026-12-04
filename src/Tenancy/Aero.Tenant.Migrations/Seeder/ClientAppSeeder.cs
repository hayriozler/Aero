using Aero.Shared.Application.Services;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Tenant.Migrations.Seeder;

// Keeps a client app whose secret comes from configuration (the internal Aero.Fids client) in step with that secret:
// creates the row, or replaces its hash when the configured secret changed. Only the hash is stored.
// Client apps for external systems are not seeded: their secrets are generated and inserted by hand.
internal sealed partial class ClientAppSeeder(
    IDbContextFactory<TenantDbContext> contextFactory, IPasswordHasherService hasher, TimeProvider clock, ILogger<ClientAppSeeder> logger)
{
    public async Task EnsureAsync(string tenantId, string clientId, string secret, CancellationToken ct)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var clientApp = await db.ClientAppSet.FirstOrDefaultAsync(c => c.Name == clientId && c.TenantId == tenantId, ct);
        if (clientApp is null)
        {
            db.ClientAppSet.Add(ClientApp.Create(clientId, tenantId, hasher.Hash(secret), clock.GetUtcNow(), null));
            await db.SaveChangesAsync(ct);
            LogClientAppCreated(logger, clientId, tenantId);
            return;
        }

        if (hasher.Verify(secret, clientApp.Secret))
            return;

        clientApp.ChangeSecret(hasher.Hash(secret), clientApp.EndDateTime);
        await db.SaveChangesAsync(ct);
        LogClientAppSecretChanged(logger, clientId, tenantId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "ClientApp '{ClientId}' provisioned for tenant {TenantId}.")]
    private static partial void LogClientAppCreated(ILogger logger, string clientId, string tenantId);

    [LoggerMessage(Level = LogLevel.Information, Message = "ClientApp '{ClientId}' of tenant {TenantId} has a new secret.")]
    private static partial void LogClientAppSecretChanged(ILogger logger, string clientId, string tenantId);
}
