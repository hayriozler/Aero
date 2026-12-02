using Aero.Fids.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Infrastructure.Persistence;

public sealed class FidsDbContextFactory : IFidsDbContextFactory
{
    public FidsDbContext Create(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<FidsDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("AeroFlight.Migrations"));
        #if DEBUG
            builder.EnableSensitiveDataLogging().EnableDetailedErrors();
        #endif
        return new FidsDbContext(builder.Options);
    }

    IFidsDbContext IFidsDbContextFactory.Create(string connectionString) => Create(connectionString);
}
