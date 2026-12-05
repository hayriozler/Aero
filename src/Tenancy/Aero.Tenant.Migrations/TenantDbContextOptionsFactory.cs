using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class TenantDbContextOptionsFactory
{
    public static DbContextOptions<TenantDbContext> Create(string? connectionString)
        => new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(TenantDesignTimeDbContextFactory).Assembly.GetName().Name)
                .MigrationsHistoryTable(TenantDbContext.MigrationHistoryTable))
            .Options;
}
