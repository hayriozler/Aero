using Aero.Tenant.Migrations.Seeder;

namespace Aero.Tenant.Tests;

public class SeedTenantsTests
{
    [Fact]
    public void Zma_is_always_seeded()
        => Assert.Contains(SeedTenants.All, t => t.Id == SeedTenants.Primary);

    // The AYT tenant is behind #if DEBUG in SeedTenants. This one test checks the configuration it was built in:
    // `dotnet test -c Debug` sees AYT, `dotnet test -c Release` must not (the deploy images are Release builds).
    [Fact]
    public void Ayt_is_seeded_in_Debug_builds_only()
    {
        var ids = SeedTenants.All.Select(t => t.Id).ToArray();
        if (SeedTenants.IsDebugBuild)
            Assert.Equal([SeedTenants.Primary, SeedTenants.DebugOnly], ids);
        else
            Assert.Equal([SeedTenants.Primary], ids);
    }

    [Fact]
    public void Tenant_ids_are_unique_three_letter_codes()
    {
        var ids = SeedTenants.All.Select(t => t.Id).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(3, id.Length));
    }
}
