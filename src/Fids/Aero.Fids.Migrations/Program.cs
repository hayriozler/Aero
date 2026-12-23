using Aero.Fids.Application.Languages;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Fids.Migrations;
using Aero.Fids.Migrations.Seeders;
using Aero.Shared.Application.Services;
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
    var options = new DbContextOptionsBuilder<FidsDbContext>();
    options.UseFidsNpgsql(Aero.Shared.Infrastructure.Tenancy.DatabaseCredentials.ForMigrations(sp.GetRequiredService<ITenantContext>().GetRequiredSettingValue(TenantInterfaceSettingConst.FidsConnectionStringKey), builder.Configuration));
    return new FidsDbContext(options.Options);
});
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.Section));
builder.Services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
builder.Services.AddScoped<FidsIdentitySeeder>();
builder.Services.AddScoped<FieldMappingSeeder>();
builder.Services.AddScoped<StatusMappingSeeder>();
builder.Services.AddScoped<DisplayClientSeeder>();
builder.Services.AddScoped<FidsSettingSeeder>();

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();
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

    if (tenantContext.GetSettingValue(TenantInterfaceSettingConst.FidsConnectionStringKey) is null)
    {
        logger.LogError("Tenant {TenantId} has no {Key} setting; skipping.", tenant.Id, TenantInterfaceSettingConst.FidsConnectionStringKey);
        continue;
    }

    var db = services.GetRequiredService<FidsDbContext>();

    var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
    logger.LogInformation("Tenant {TenantId}: applying {Count} migration(s).", tenant.Id, pending.Count);
    await db.Database.MigrateAsync(ct);
    await RuntimeRoleGrants.ApplyAsync((NpgsqlConnection)db.Database.GetDbConnection(), builder.Configuration, "Fids",
        ["public"], "public.\"MigrationHistory\"", logger, ct);

    await services.GetRequiredService<FidsIdentitySeeder>().SeedAsync(ct);
    await services.GetRequiredService<FieldMappingSeeder>().SeedAsync(ct);
    await services.GetRequiredService<StatusMappingSeeder>().SeedAsync(ct);
    await services.GetRequiredService<DisplayClientSeeder>().SeedAsync(ct);
    await services.GetRequiredService<FidsSettingSeeder>().SeedAsync(ct);
    var languageRows = await ScreenLanguageSeeder.SeedAsync(db, ct);
    if (languageRows > 0)
        logger.LogInformation("Tenant {TenantId}: seeded {Count} screen language row(s).", tenant.Id, languageRows);
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);
}

logger.LogInformation("All tenants migrated and seeded.");
return 0;
