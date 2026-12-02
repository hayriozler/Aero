using Aero.TextMessageParser.Infrastructure.Persistence;
using Aero.TextMessageParser.Migrations;
using Aero.Shared.Application.Tenancy;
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

builder.Services.AddTenant(tenantConnectionString, encryptionKey);
using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();
var ct = CancellationToken.None;

var tenants = await host.Services.GetRequiredService<ITenantStore>().GetActiveTenantsAsync(ct);
if (tenants.Count == 0)
{
    Console.Error.WriteLine("No active tenants found. Run the tenant migrations first: they create the tenants.");
    return 1;
}

foreach (var tenant in tenants)
{
    var options = new DbContextOptionsBuilder<TextMessageParserDbContext>();
    options.UseTextMessageParserNpgsql(tenant.ConnectionString);
    await using var db = new TextMessageParserDbContext(options.Options);

    if (!db.Database.GetMigrations().Any())
    {
        Console.Error.WriteLine("No migrations found. Run: dotnet ef migrations add InitialCreate --project src/TextMessageParser/Aero.TextMessageParser.Migrations");
        return 1;
    }

    var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
    logger.LogInformation("Tenant {TenantId}: applying {Count} migration(s).", tenant.Id, pending.Count);
    // MigrateAsync also creates the database when it does not exist yet.
    await db.Database.MigrateAsync(ct);
    logger.LogInformation("Tenant {TenantId} done.", tenant.Id);
}

return 0;
