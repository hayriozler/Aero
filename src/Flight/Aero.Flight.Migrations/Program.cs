using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Migrations;
using Aero.Flight.Migrations.Seeders;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Infrastructure.Tenancy;
using Aero.Shared.WebUtilities.DependencyInjections;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddMigrationSources(args);

var tenantConnectionString = builder.Configuration.GetConnectionString("tenant");
var encryptionKey = builder.Configuration["Tenancy:EncryptionKey"];
if (string.IsNullOrWhiteSpace(tenantConnectionString) || string.IsNullOrWhiteSpace(encryptionKey))
{
    Console.Error.WriteLine("ConnectionStrings:tenant and Tenancy:EncryptionKey are required. The AppHost passes both.");
    return 1;
}

builder.Services.AddTenant(tenantConnectionString, encryptionKey);
builder.Services.AddScoped(sp =>
{
    var options = new DbContextOptionsBuilder<AeroFlightDbContext>();
    options.UseFlightNpgsql(Aero.Shared.Infrastructure.Tenancy.DatabaseCredentials.ForMigrations(sp.GetRequiredService<ITenantContext>().GetRequiredSettingValue(TenantInterfaceSettingConst.FlightConnectionStringKey), builder.Configuration))
        .AddInterceptors(new SeedAuditInterceptor());
    return new AeroFlightDbContext(options.Options);
});
builder.Services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
builder.Services.AddScoped<IFlightDbContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());

builder.Services.AddMemoryCache();
builder.Services.AddScoped<IAeroConfigManager, AeroConfigManager>();
builder.Services.AddScoped<IResourceDefaultStatusResolver, ResourceDefaultStatusResolver>();
builder.Services.AddSingleton<FlightRuleFieldCatalog>();
builder.Services.AddSingleton<PasswordHasherService>();
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.Section));

builder.Services.AddScoped<IdentitySeeder>();
builder.Services.AddScoped<ResourceSeeder>();
builder.Services.AddScoped<JobScheduleSeeder>();
builder.Services.AddScoped<AeroConfigSeeder>();
builder.Services.AddScoped<RuleCatalogSeeder>();
#if DEBUG
builder.Services.AddScoped<TestRulesSeeder>();
builder.Services.AddScoped<FlightSeeder>();
#endif

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();

var ct = CancellationToken.None;
var tenants = await host.Services.GetRequiredService<ITenantStore>().GetActiveTenantsAsync(ct);
if (tenants.Count == 0)
{
    logger.LogError("No active tenants found. Run the tenant migrations first: they create the tenants.");
    return 1;
}
foreach (var tenant in tenants)
{
    await using var scope = host.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var tenantContext = services.GetRequiredService<ITenantContext>();
    tenantContext.Set(tenant);

    if (tenantContext.GetSettingValue(TenantInterfaceSettingConst.FlightConnectionStringKey) is null)
    {
        logger.LogError("Tenant {TenantId} has no {Key} setting; skipping.", tenant.Id, TenantInterfaceSettingConst.FlightConnectionStringKey);
        continue;
    }

    var db = services.GetRequiredService<AeroFlightDbContext>();
    if (!db.Database.GetMigrations().Any())
    {
        Console.Error.WriteLine("No migrations found. Run: dotnet ef migrations add InitialCreate --project src/Flight/Aero.Flight.Migrations --context AeroFlightDbContext");
        return 1;
    }

    logger.LogInformation("Migrating and seeding tenant {TenantId}...", tenant.Id);
    await CountryTypeBackfill.RunBeforeAsync(db, logger, ct);
    await db.Database.MigrateAsync(ct);
    // The model schemas, plus public where the sequences and the history table are.
    await RuntimeRoleGrants.ApplyAsync((NpgsqlConnection)db.Database.GetDbConnection(), builder.Configuration, "Flight",
        ["audits", "identity", "metadata", "ops", "public"], "public.\"MigrationsHistory\"", logger, ct);

    await services.GetRequiredService<IdentitySeeder>().SeedAsync(ct);
    await services.GetRequiredService<ResourceSeeder>().SeedAsync(ct);
    await services.GetRequiredService<JobScheduleSeeder>().SeedAsync(ct);
    await services.GetRequiredService<AeroConfigSeeder>().SeedAsync(ct);
    await services.GetRequiredService<RuleCatalogSeeder>().SeedAsync(ct);
#if DEBUG
    await services.GetRequiredService<TestRulesSeeder>().SeedAsync(ct);
    await services.GetRequiredService<FlightSeeder>().SeedAsync(ct);
#endif
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);
}

logger.LogInformation("All tenants migrated and seeded.");
return 0;
