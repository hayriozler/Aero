using Aero.Scanner.Api.Persistence;
using Microsoft.EntityFrameworkCore.Design;

namespace Aero.Scanner.Migrations;

internal sealed class ScannerDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AeroScanDataContext>
{
    public AeroScanDataContext CreateDbContext(string[] args)
        => new(ScannerDbContextOptionsFactory.Create(ScannerConnectionString.Resolve(args)));
}
