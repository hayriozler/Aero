using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Infrastructure.Tenancy;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Tenant.Migrations.Seeder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddMigrationSources(args);

var tenantConnectionString = TenantConnectionString.Resolve(args);
var encryptionKey = builder.Configuration["Tenancy:EncryptionKey"];
if (string.IsNullOrWhiteSpace(tenantConnectionString) || string.IsNullOrWhiteSpace(encryptionKey))
{
    Console.Error.WriteLine("ConnectionStrings:tenant and Tenancy:EncryptionKey are required. The AppHost passes both.");
    return 1;
}
builder.Services.AddTenant(tenantConnectionString, encryptionKey);
builder.Services.AddScoped<ClientAppSeeder>();

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();

var db = host.Services.GetRequiredService<TenantDbContext>();

var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
if (pending.Count != 0)
{
    logger.LogInformation("Applying {count} migration(s): {pending}", pending.Count, string.Join(", ", pending));
}
else
{
    logger.LogInformation("The database is up to date.");
}
await db.Database.MigrateAsync();
var provisioner = host.Services.GetRequiredService<ITenantProvisioner>();

// FIDS calls the Flight API as the Aero.Fids client app with this secret (the AppHost passes the same value to FIDS).
// Other client apps (external systems) are inserted by hand with the hash of a secret generated for them.
var fidsClientSecret = builder.Configuration["ClientApps:Fids:Secret"];
if (string.IsNullOrWhiteSpace(fidsClientSecret))
    logger.LogWarning("ClientApps:Fids:Secret is not set; the {ClientId} client app is not created or updated.", ClientAppIds.Fids);

await using var seedScope = host.Services.CreateAsyncScope();
var clientAppSeeder = seedScope.ServiceProvider.GetRequiredService<ClientAppSeeder>();
(string Id, string Name)[] airports = [("AYT", "AYT AIRPORT"), ("SAW", "SAW AIRPORT")];
foreach (var (tenantId, name) in airports)
{
    // Connection strings are passed as plain text and flagged IsEncrypted: the provisioner encrypts them when it stores them.
    await UpsertAirportAsync(tenantId, name);

    // A client app references its tenant, so it is created after the upsert.
    if (!string.IsNullOrWhiteSpace(fidsClientSecret))
        await clientAppSeeder.EnsureAsync(tenantId, ClientAppIds.Fids, fidsClientSecret, CancellationToken.None);
}

logger.LogInformation("Done.");
return 0;

async Task UpsertAirportAsync(string tenantId, string name)
{
    string Database(string suffix) => new NpgsqlConnectionStringBuilder(tenantConnectionString) { Database = $"{tenantId}_{suffix}" }.ConnectionString;

    var interfaces = new List<TenantInterfaceInfo>
    {
        new(TenantInterfaceSettingConst.FlightInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.FlightConnectionStringKey, Database(TenantInterfaceSettingConst.FlightConnectionStringSuffix), true),
            new(TenantInterfaceSettingConst.FlightHomeAirportKey, tenantId),
        ]),
        new(TenantInterfaceSettingConst.ScannerInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.ScannerConnectionStringKey, Database(TenantInterfaceSettingConst.ScannerConnectionStringSuffix), true),
        ]),
        new(TenantInterfaceSettingConst.FidsInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.FidsConnectionStringKey, Database(TenantInterfaceSettingConst.FidsConnectionStringSuffix), true),
        ]),
        new(TenantInterfaceSettingConst.TextParserInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.TextParserConnectionStringKey, Database(TenantInterfaceSettingConst.TextParserConnectionStringSuffix), true),
            new(TenantInterfaceSettingConst.TextParserHomeAirportKey, tenantId),
        ]),
    };
    await provisioner.UpsertTenantAsync(tenantId, name, interfaces, true);
}
