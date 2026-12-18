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
builder.Services.AddScoped<TimezoneSeeder>();

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();

var db = host.Services.GetRequiredService<TenantDbContext>();
await MigrationHistoryUpgrade.RunAsync(db);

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

// The time zones a tenant (and Flight's airports) can be in. Before the tenants: their time zone must be in the list.
await using (var timezoneScope = host.Services.CreateAsyncScope())
    await timezoneScope.ServiceProvider.GetRequiredService<TimezoneSeeder>().SeedAsync(CancellationToken.None);
var timezones = host.Services.GetRequiredService<ITimezoneCatalog>();

// FIDS calls the Flight API as the Aero.Fids client app with this secret (the AppHost passes the same value to FIDS).
// Other client apps (external systems) are inserted by hand with the hash of a secret generated for them.
var fidsClientSecret = builder.Configuration["ClientApps:Fids:Secret"];
if (string.IsNullOrWhiteSpace(fidsClientSecret))
    logger.LogWarning("ClientApps:Fids:Secret is not set; the {ClientId} client app is not created or updated.", ClientAppIds.Fids);

// The Scanner reads flights from the Flight API the same way, as the Aero.Scanner client app.
var scannerClientSecret = builder.Configuration["ClientApps:Scanner:Secret"];
if (string.IsNullOrWhiteSpace(scannerClientSecret))
    logger.LogWarning("ClientApps:Scanner:Secret is not set; the {ClientId} client app is not created or updated.", ClientAppIds.Scanner);

// The Text Message Parser reads messages from the API the same way, as the Aero.TextMessageParser client app.
// ClientApps__TextMessageParser__Secret
var textMessageParserClientSecret = builder.Configuration["ClientApps:TextMessageParser:Secret"];
if (string.IsNullOrWhiteSpace(textMessageParserClientSecret))
    logger.LogWarning("ClientApps:TextMessageParser:Secret is not set; the {ClientId} client app is not created or updated.", ClientAppIds.TextMessageParser);

await using var seedScope = host.Services.CreateAsyncScope();
var clientAppSeeder = seedScope.ServiceProvider.GetRequiredService<ClientAppSeeder>();
// TimeZone: the IANA id of the airport's time zone, from the Timezone table.
(string Id, string Name, string TimeZone)[] airports = [("ZMA", "Zeta Metro Airport", "UTC")];
foreach (var (tenantId, name, timeZone) in airports)
{
    // Connection strings are passed as plain text and flagged IsEncrypted: the provisioner encrypts them when it stores them.
    await UpsertAirportAsync(tenantId, name, timeZone);

    // A client app references its tenant, so it is created after the upsert.
    if (!string.IsNullOrWhiteSpace(fidsClientSecret))
        await clientAppSeeder.EnsureAsync(tenantId, ClientAppIds.Fids, fidsClientSecret, CancellationToken.None);

    if (!string.IsNullOrWhiteSpace(scannerClientSecret))
        await clientAppSeeder.EnsureAsync(tenantId, ClientAppIds.Scanner, scannerClientSecret, CancellationToken.None);

    if (!string.IsNullOrWhiteSpace(textMessageParserClientSecret))
        await clientAppSeeder.EnsureAsync(tenantId, ClientAppIds.TextMessageParser, textMessageParserClientSecret, CancellationToken.None);
}

logger.LogInformation("Done.");
return 0;

async Task UpsertAirportAsync(string tenantId, string name, string timeZone)
{
    string Database(string suffix, string interfaceName) => Aero.Shared.Infrastructure.Tenancy.DatabaseCredentials.ForInterface(new NpgsqlConnectionStringBuilder(tenantConnectionString) { Database = $"{tenantId}_{suffix}" }.ConnectionString, builder.Configuration, interfaceName);

    if (!await timezones.ExistsAsync(timeZone))
        throw new InvalidOperationException($"Tenant {tenantId}: time zone '{timeZone}' is not in the Timezone table.");

    var interfaces = new List<TenantInterfaceInfo>
    {
        new(TenantInterfaceSettingConst.FlightInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.FlightConnectionStringKey, Database(TenantInterfaceSettingConst.FlightConnectionStringSuffix, "Flight"), true),
            new(TenantInterfaceSettingConst.FlightHomeAirportKey, tenantId),
            new(TenantInterfaceSettingConst.FlightTimeZoneKey, timeZone),
        ]),
        new(TenantInterfaceSettingConst.ScannerInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.ScannerConnectionStringKey, Database(TenantInterfaceSettingConst.ScannerConnectionStringSuffix, "Scanner"), true),
            new(TenantInterfaceSettingConst.ScannerTimeZoneKey, timeZone),
        ]),
        new(TenantInterfaceSettingConst.FidsInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.FidsConnectionStringKey, Database(TenantInterfaceSettingConst.FidsConnectionStringSuffix, "Fids"), true),
            new(TenantInterfaceSettingConst.FidsTimeZoneKey, timeZone),
        ]),
        new(TenantInterfaceSettingConst.TextParserInterfaceCodeKey,
        [
            new(TenantInterfaceSettingConst.TextParserConnectionStringKey, Database(TenantInterfaceSettingConst.TextParserConnectionStringSuffix, "TextParser"), true),
            new(TenantInterfaceSettingConst.TextParserHomeAirportKey, tenantId),
        ]),
    };
    await provisioner.UpsertTenantAsync(tenantId, name, interfaces, true);
}
