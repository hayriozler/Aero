using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Design;

internal sealed class TenantDesignTimeDbContextFactory : IDesignTimeDbContextFactory<TenantDbContext>
{
    public TenantDbContext CreateDbContext(string[] args) =>
     new(TenantDbContextOptionsFactory.Create(TenantConnectionString.Resolve(args)));
}
