using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

internal static class TenantMigrationsConfiguration
{
    public static IConfigurationBuilder AddMigrationSources(this IConfigurationBuilder builder, string[] args) =>
        builder.AddUserSecrets(typeof(TenantMigrationsConfiguration).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

    public static DbContextOptionsBuilder UseTenantNpgsql(this DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(typeof(TenantMigrationsConfiguration).Assembly.GetName().Name)
            .MigrationsHistoryTable(TenantDbContext.MigrationHistoryTable));
}


