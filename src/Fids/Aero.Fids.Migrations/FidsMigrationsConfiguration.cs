using Aero.Fids.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Aero.Fids.Migrations;

internal static class FidsMigrationsConfiguration
{
    // Later sources win, so environment variables from the AppHost override user secrets.
    public static IConfigurationBuilder AddMigrationSources(this IConfigurationBuilder builder, string[] args) =>
        builder.AddUserSecrets(typeof(FidsMigrationsConfiguration).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

    public static DbContextOptionsBuilder UseFidsNpgsql(this DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(typeof(FidsMigrationsConfiguration).Assembly.GetName().Name)
            .MigrationsHistoryTable("MigrationsHistory"));
}

internal sealed class FidsDesignTimeDbContextFactory : IDesignTimeDbContextFactory<FidsDbContext>
{
    public FidsDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddMigrationSources(args).Build();
        // The connection string is not used to generate a migration, so a placeholder is enough.
        var connectionString = configuration.GetConnectionString("fids") ?? "Host=localhost;Database=design-time";
        var options = new DbContextOptionsBuilder<FidsDbContext>();
        options.UseFidsNpgsql(connectionString);
        return new FidsDbContext(options.Options);
    }
}
