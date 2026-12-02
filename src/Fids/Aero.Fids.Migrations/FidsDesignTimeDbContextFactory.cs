using Aero.Fids.Infrastructure.Persistence;
using Aero.Fids.Migrations;
using Microsoft.EntityFrameworkCore.Design;

internal sealed class FidsDesignTimeDbContextFactory : IDesignTimeDbContextFactory<FidsDbContext>
{
    public FidsDbContext CreateDbContext(string[] args) =>
     new(FidsDbContextOptionsFactory.Create(FidsConnectionString.Resolve(args)));
}
