using System.Security.Cryptography;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Tenant.Migrations.Seeder;

// Creates a client application (id and random secret) for a tenant once; an existing one keeps its secret.
// Services read the secret from the catalog through IClientAppManager, so nobody needs to know it.
internal sealed partial class ClientAppSeeder(
    IDbContextFactory<TenantDbContext> contextFactory, IStringProtector protector, TimeProvider clock, ILogger<ClientAppSeeder> logger)
{
    private const int _secretLength = 32;

    public async Task SeedAsync(string tenantId, string clientId, CancellationToken ct)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        if (await db.ClientAppSet.AnyAsync(c => c.Name == clientId && c.TenantId == tenantId, ct))
            return;

        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(_secretLength));
        db.ClientAppSet.Add(ClientApp.Create(clientId, tenantId, protector.Protect(secret), clock.GetUtcNow(), null));
        await db.SaveChangesAsync(ct);
        LogClientAppCreated(logger, clientId, tenantId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "ClientApp '{ClientId}' provisioned for tenant {TenantId}.")]
    private static partial void LogClientAppCreated(ILogger logger, string clientId, string tenantId);
}
