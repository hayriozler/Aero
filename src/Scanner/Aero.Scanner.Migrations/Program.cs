using Aero.Scanner.Api.Persistence;
using Aero.Scanner.Migrations;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.WebUtilities.DependencyInjections;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddMigrationSources(args);

var tenantConnectionString = builder.Configuration.GetConnectionString("tenant");
var encryptionKey = builder.Configuration["Tenancy:EncryptionKey"];
if (string.IsNullOrWhiteSpace(tenantConnectionString) || string.IsNullOrWhiteSpace(encryptionKey))
{
    Console.Error.WriteLine("ConnectionStrings:tenant and Tenancy:EncryptionKey are required. The AppHost passes both.");
    return 1;
}

// The catalog database itself is migrated by Aero.Tenant.Migrations, which also creates the tenants.
builder.Services.AddTenant(tenantConnectionString, encryptionKey);

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Aero.Scanner.Migrations");
var ct = CancellationToken.None;

var tenants = await host.Services.GetRequiredService<ITenantStore>().GetActiveTenantsAsync(ct);
if (tenants.Count == 0)
{
    Console.Error.WriteLine("No active tenants found. Run Aero.Tenant.Migrations first: it creates the tenants.");
    return 1;
}

foreach (var tenant in tenants)
{
    // Aero.Tenant.Migrations stores each tenant's Scanner database as the SCANNER.ConnectionString setting.
    var scannerConnectionString = tenant.FindSetting(TenantInterfaceSettingConst.ScannerConnectionStringKey);
    if (scannerConnectionString is null)
    {
        logger.LogWarning("Tenant {TenantId} has no {Key} setting; skipping.", tenant.Id, TenantInterfaceSettingConst.ScannerConnectionStringKey);
        continue;
    }

    var options = new DbContextOptionsBuilder<AeroScanDataContext>();
    options.UseScannerNpgsql(scannerConnectionString);
    await using var db = new AeroScanDataContext(options.Options);

    var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
    logger.LogInformation("Tenant {TenantId}: applying {Count} migration(s).", tenant.Id, pending.Count);
    // MigrateAsync also creates the database when it does not exist yet.
    await db.Database.MigrateAsync(ct);
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);
}

logger.LogInformation("All tenants migrated.");
return 0;
