using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Aero.Flight.Migrations;

internal static class FlightMigrationsConfiguration
{
    // Later sources win, so environment variables from the AppHost override user secrets.
    public static IConfigurationBuilder AddMigrationSources(this IConfigurationBuilder builder, string[] args) =>
        builder.AddUserSecrets(typeof(FlightMigrationsConfiguration).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

    public static DbContextOptionsBuilder UseFlightNpgsql(this DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(typeof(FlightMigrationsConfiguration).Assembly.GetName().Name)
            .MigrationsHistoryTable("MigrationsHistory")
            .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
}

internal sealed class AeroFlightDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AeroFlightDbContext>
{
    public AeroFlightDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddMigrationSources(args).Build();
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>();
        options.UseFlightNpgsql(configuration.GetConnectionString("flight"));
        return new AeroFlightDbContext(options.Options);
    }
}
