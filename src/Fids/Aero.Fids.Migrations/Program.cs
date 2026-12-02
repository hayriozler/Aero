using Aero.Fids.Infrastructure.Persistence;
using Aero.Fids.Migrations;
using Aero.Fids.Migrations.Seeders;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Application.Services;
using Aero.Shared.WebUtilities.DependencyInjections;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

// Later sources win, so environment variables from the AppHost override user secrets.
builder.Configuration
    .AddUserSecrets(typeof(SeedOptions).Assembly, optional: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

var tenantConnectionString = builder.Configuration.GetConnectionString("tenant");
var encryptionKey = builder.Configuration["Tenancy:EncryptionKey"];
if (string.IsNullOrWhiteSpace(tenantConnectionString) || string.IsNullOrWhiteSpace(encryptionKey))
{
    Console.Error.WriteLine("ConnectionStrings:tenant and Tenancy:EncryptionKey are required. The AppHost passes both.");
    return 1;
}

// The catalog database itself is migrated by Aero.Tenant.Migrations; the tenants are created by Aero.Flight.Migrations.
builder.Services.AddTenant(tenantConnectionString, encryptionKey);
builder.Services.AddScoped<TenantFidsConnection>();
builder.Services.AddScoped(sp => new FidsDbContext(FidsDbContextOptionsFactory.Create(sp.GetRequiredService<TenantFidsConnection>().Value)));
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.Section));
builder.Services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
builder.Services.AddScoped<FidsIdentitySeeder>();
builder.Services.AddScoped<FieldMappingSeeder>();
builder.Services.AddScoped<StatusMappingSeeder>();

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();
var ct = CancellationToken.None;

var tenants = await host.Services.GetRequiredService<ITenantStore>().GetActiveAsync(ct);
if (tenants.Count == 0)
{
    Console.Error.WriteLine("No active tenants found. Run Aero.Flight.Migrations first: it creates the tenants.");
    return 1;
}

var interfaceSettings = host.Services.GetRequiredService<IInterfaceSettingsManager>();
foreach (var tenant in tenants)
{
    // One FIDS database per tenant, on the same server as the catalog. The web app finds it through this setting.
    var fidsConnectionString = FidsConnectionStrings.ForTenant(tenantConnectionString, tenant.Id);
    await interfaceSettings.SetAsync(tenant.Id, InterfaceSettingKeys.FidsConnectionString, fidsConnectionString, ct);

    await using var scope = host.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    services.GetRequiredService<TenantFidsConnection>().Value = fidsConnectionString;

    var db = services.GetRequiredService<FidsDbContext>();
    var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
    logger.LogInformation("Tenant {TenantId}: applying {Count} migration(s).", tenant.Id, pending.Count);
    await db.Database.MigrateAsync(ct);

    await services.GetRequiredService<FidsIdentitySeeder>().SeedAsync(ct);
    await services.GetRequiredService<FieldMappingSeeder>().SeedAsync(ct);
    await services.GetRequiredService<StatusMappingSeeder>().SeedAsync(ct);
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);
}

logger.LogInformation("All tenants migrated and seeded.");
return 0;

namespace Aero.Fids.Migrations
{
    // The FIDS connection string of the tenant being processed, per scope.
    internal sealed class TenantFidsConnection
    {
        public string Value { get; set; } = string.Empty;
    }
}
