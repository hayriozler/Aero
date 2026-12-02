using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var connectionString = TenantConnectionString.Resolve(args);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("Connection string 'tenant' is not configured. Pass --ConnectionStrings:tenant=<value>, set ConnectionStrings__tenant or add it to the user secrets.");
    return 1;
}

await using var db = new TenantDbContext(TenantDbContextOptionsFactory.Create(connectionString));
var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
Console.WriteLine(pending.Count == 0
    ? "The database is up to date."
    : $"Applying {pending.Count} migration(s): {string.Join(", ", pending)}");
await db.Database.MigrateAsync();
Console.WriteLine("Done.");
return 0;

