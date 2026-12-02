using Aero.Flight.Migrations;
using Aero.Flight.Migrations.Seeders;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Application.Services;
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

// The catalog database itself is migrated by Aero.Tenant.Migrations.
builder.Services.AddTenant(tenantConnectionString, encryptionKey);
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped(sp =>
{
    var options = new DbContextOptionsBuilder<AeroFlightDbContext>();
    options.UseFlightNpgsql(sp.GetRequiredService<ITenantContext>().ConnectionString)
        .AddInterceptors(new SeedAuditInterceptor());
    return new AeroFlightDbContext(options.Options);
});
builder.Services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());

builder.Services.AddMemoryCache();
builder.Services.AddScoped<IAeroConfigManager, AeroConfigManager>();
builder.Services.AddScoped<IResourceDefaultStatusResolver, ResourceDefaultStatusResolver>();
builder.Services.AddSingleton<FlightRuleFieldCatalog>();
builder.Services.AddSingleton<PasswordHasherService>();
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.Section));

builder.Services.AddScoped<IdentitySeeder>();
builder.Services.AddScoped<ClientAppSeeder>();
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

var provisioner = host.Services.GetRequiredService<ITenantProvisioner>();
await provisioner.UpsertAsync("ayt", "AYT AODB", AeroFlightConnectionStrings.ForTenant(tenantConnectionString, "ayt"), "AYT");
await provisioner.UpsertAsync("saw", "SAW AODB", AeroFlightConnectionStrings.ForTenant(tenantConnectionString, "saw"), "SAW");

var ct = CancellationToken.None;
foreach (var tenant in await host.Services.GetRequiredService<ITenantStore>().GetActiveAsync(ct))
{
    await using var scope = host.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    services.GetRequiredService<ITenantContext>().Set(tenant);

    var db = services.GetRequiredService<AeroFlightDbContext>();
    if (!db.Database.GetMigrations().Any())
    {
        Console.Error.WriteLine("No migrations found. Run: dotnet ef migrations add InitialCreate --project Migrations/Aero.Flight.Migrations");
        return 1;
    }

    logger.LogInformation("Migrating and seeding tenant {TenantId}...", tenant.Id);
    await db.Database.MigrateAsync(ct);

    await services.GetRequiredService<IdentitySeeder>().SeedAsync(ct);
    if (tenant.Id == "ayt")
        await services.GetRequiredService<ClientAppSeeder>().SeedAsync(ct);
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
