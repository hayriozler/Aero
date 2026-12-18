using Aero.Scanner.Application.Flights;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Migrations;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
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
builder.Services.AddScoped(sp =>
{
    var options = new DbContextOptionsBuilder<AeroScanDataContext>();
    options.UseScannerNpgsql(Aero.Shared.Infrastructure.Tenancy.DatabaseCredentials.ForMigrations(sp.GetRequiredService<ITenantContext>().GetRequiredSettingValue(TenantInterfaceSettingConst.ScannerConnectionStringKey), builder.Configuration));
    return new AeroScanDataContext(options.Options);
});

builder.Services.AddScoped<ITenantTimeZone, TenantTimeZone>();
builder.Services.AddScoped<FlightLocalDateBackfill>();
builder.Services.AddScoped<FlightNumberRepair>();
builder.Services.AddScoped<TrackingHistoryCopy>();
builder.Services.AddScoped<DataSeedService>();
builder.Services.AddScoped<DataSeedFakerService>();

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
    await using var scope = host.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var tenantContext = services.GetRequiredService<ITenantContext>();
    tenantContext.Set(tenant);

    if (tenantContext.GetSettingValue(TenantInterfaceSettingConst.ScannerConnectionStringKey) is null)
    {
        logger.LogError("Tenant {TenantId} has no {Key} setting; skipping.", tenant.Id, TenantInterfaceSettingConst.ScannerConnectionStringKey);
        continue;
    }

    var db = services.GetRequiredService<AeroScanDataContext>();

    var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
    logger.LogInformation("Tenant {TenantId}: applying {Count} migration(s).", tenant.Id, pending.Count);
    // MigrateAsync also creates the database when it does not exist yet.
    await db.Database.MigrateAsync(ct);

    // Needs the tenant's time zone, so it is done here and not in the migration.
    var filled = await services.GetRequiredService<FlightLocalDateBackfill>().RunAsync(ct);
    logger.LogInformation("Tenant {TenantId}: local date filled on {Count} flight(s).", tenant.Id, filled);

    var (repaired, unrepairable) = await services.GetRequiredService<FlightNumberRepair>().RunAsync(ct);
    logger.LogInformation("Tenant {TenantId}: flight number corrected on {Count} flight(s).", tenant.Id, repaired);
    if (unrepairable > 0)
        logger.LogWarning("Tenant {TenantId}: {Count} flight(s) have a flight number with the airline code that may have been cut; no message matches them until the flight system sends them again.", tenant.Id, unrepairable);

    // After the two repairs, because an event keeps the flight's date and number as they are when it is copied. Runs on every start,
    // so rows the old tables got since the last run are copied too.
    var station = tenant.HomeAirport.Trim().ToUpperInvariant();
    if (station.Length != 3)
        logger.LogError("Tenant {TenantId}: the home airport '{Station}' is not an airport code, so the bag history was not copied.", tenant.Id, station);
    else
    {
        var copied = await services.GetRequiredService<TrackingHistoryCopy>().RunAsync(station, ct);
        logger.LogInformation("Tenant {TenantId}: {Count} bag event(s) copied to the tracking events.", tenant.Id, copied);
    }
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);

    // Reference data and roles are seeded on every run. Initial users need Seed:AdminPassword (the AppHost passes it as `Seed__AdminPassword`).
    await services.GetRequiredService<DataSeedService>().SeedAsync();

#if DEBUG
    // Demo flights, contracts and handlers exist only in Debug builds.
    await services.GetRequiredService<DataSeedFakerService>().FeedDummyDataAsync(25);
#endif
}

logger.LogInformation("All tenants migrated.");
return 0;
