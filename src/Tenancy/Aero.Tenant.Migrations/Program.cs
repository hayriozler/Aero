using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Infrastructure.Tenancy;
using Aero.Shared.WebUtilities.DependencyInjections;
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

// Connection strings are passed as plain text and flagged IsEncrypted: the provisioner encrypts them when it stores them.
await UpsertAirportAsync("AYT", "AYT AIRPORT");
await UpsertAirportAsync("SAW", "SAW AIRPORT");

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
