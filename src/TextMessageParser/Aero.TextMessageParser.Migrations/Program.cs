using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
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
using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();
var ct = CancellationToken.None;

var tenants = await host.Services.GetRequiredService<ITenantStore>().GetActiveTenantsAsync(ct);
if (tenants.Count == 0)
{
    logger.LogError("No active tenants found. Run the tenant migrations first: they create the tenants.");
    return 1;
}
var stringProtector = host.Services.GetRequiredService<IStringProtector>();
foreach (var tenant in tenants)
{
    var options = new DbContextOptionsBuilder<TextMessageParserDbContext>();
    var textParserConnectionString = tenant.TenantInterfaces.Where(p => p.InterfaceCode == tenant.Name).Where(p => p.Settings.Any(s => s.Key == TenantInterfaceSettingConst.TextParserConnectionStringKey)).SelectMany(p => p.Settings).ToDictionary(p => p.Key, p => p.Value)
        .GetValueOrDefault(TenantInterfaceSettingConst.TextParserConnectionStringKey);
    if (textParserConnectionString is null)
    {
        logger.LogError("Text parser connection string not found for tenant {TenantId}.", tenant.Id);
        return 1;
    }
    var unprotectedConnectionString = stringProtector.Unprotect(textParserConnectionString);
    options.UseTextMessageParserNpgsql(unprotectedConnectionString);
    await using var db = new TextMessageParserDbContext(options.Options);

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
