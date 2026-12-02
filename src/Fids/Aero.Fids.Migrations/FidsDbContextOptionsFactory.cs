using Aero.Fids.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class FidsDbContextOptionsFactory
{
    public static DbContextOptions<FidsDbContext> Create(string? connectionString)
        => new DbContextOptionsBuilder<FidsDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(FidsDesignTimeDbContextFactory).Assembly.GetName().Name)
                .MigrationsHistoryTable("__MigrationsHistory"))
            .Options;
}
