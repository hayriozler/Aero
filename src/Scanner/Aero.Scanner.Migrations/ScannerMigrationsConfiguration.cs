using Aero.Scanner.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Aero.Scanner.Migrations;

internal static class ScannerMigrationsConfiguration
{
    // Scanner.Api keeps the history table in the same schema, so a database migrated here is recognised there.
    public const string HistorySchema = "references";

    // Later sources win, so environment variables from the AppHost override user secrets.
    public static IConfigurationBuilder AddMigrationSources(this IConfigurationBuilder builder, string[] args) =>
        builder.AddUserSecrets(typeof(ScannerMigrationsConfiguration).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

    public static DbContextOptionsBuilder UseScannerNpgsql(this DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(typeof(ScannerMigrationsConfiguration).Assembly.GetName().Name)
            .MigrationsHistoryTable("MigrationsHistory", HistorySchema));
}

internal sealed class ScannerDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AeroScanDataContext>
{
    public AeroScanDataContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddMigrationSources(args).Build();
        // The connection string is not used to generate a migration, so a placeholder is enough.
        var connectionString = configuration.GetConnectionString("scanner") ?? "Host=localhost;Database=design-time";
        var options = new DbContextOptionsBuilder<AeroScanDataContext>();
        options.UseScannerNpgsql(connectionString);
        return new AeroScanDataContext(options.Options);
    }
}
