using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Aero.TextMessageParser.Migrations;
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

builder.Services.AddTenant(tenantConnectionString, encryptionKey);
builder.Services.AddScoped(sp =>
{
    var options = new DbContextOptionsBuilder<TextMessageParserDbContext>();
    options.UseTextMessageParserNpgsql(Aero.Shared.Infrastructure.Tenancy.DatabaseCredentials.ForMigrations(sp.GetRequiredService<ITenantContext>().GetRequiredSettingValue(TenantInterfaceSettingConst.TextParserConnectionStringKey), builder.Configuration));
    return new TextMessageParserDbContext(options.Options);
});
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

    if (tenantContext.GetSettingValue(TenantInterfaceSettingConst.TextParserConnectionStringKey) is null)
    {
        logger.LogError("Tenant {TenantId} has no {Key} setting; skipping.", tenant.Id, TenantInterfaceSettingConst.TextParserConnectionStringKey);
        continue;
    }

    var db = services.GetRequiredService<TextMessageParserDbContext>();

    if (!db.Database.GetMigrations().Any())
    {
        logger.LogError("No migrations found. Run: dotnet ef migrations add InitialCreate --project src/TextMessageParser/Aero.TextMessageParser.Migrations");
        return 1;
    }

    var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
    logger.LogInformation("Tenant {TenantId}: applying {Count} migration(s).", tenant.Id, pending.Count);
    await db.Database.MigrateAsync(ct);
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);
}

return 0;
