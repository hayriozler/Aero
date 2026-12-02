using Aero.Scanner.Api.Persistence;
using Aero.Scanner.Migrations;
using Microsoft.EntityFrameworkCore;

var connectionString = ScannerConnectionString.Resolve(args);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("Connection string 'aeroscan' is not configured. Pass --ConnectionStrings:aeroscan=<value>, set ConnectionStrings__aeroscan or add it to the user secrets. The AppHost passes it.");
    return 1;
}

await using var db = new AeroScanDataContext(ScannerDbContextOptionsFactory.Create(connectionString));
var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
Console.WriteLine(pending.Count == 0
    ? "The database is up to date."
    : $"Applying {pending.Count} migration(s): {string.Join(", ", pending)}");
await db.Database.MigrateAsync();
Console.WriteLine("Done.");
return 0;
