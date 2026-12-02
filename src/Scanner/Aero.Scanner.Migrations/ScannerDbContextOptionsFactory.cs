using Aero.Scanner.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Migrations;

internal static class ScannerDbContextOptionsFactory
{
    // Scanner.Api keeps the history table in the same schema, so a database migrated here is recognised there.
    public const string HistorySchema = "references";

    public static DbContextOptions<AeroScanDataContext> Create(string? connectionString)
        => new DbContextOptionsBuilder<AeroScanDataContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(ScannerDbContextOptionsFactory).Assembly.GetName().Name)
                .MigrationsHistoryTable("__MigrationsHistory", HistorySchema))
            .Options;
}
