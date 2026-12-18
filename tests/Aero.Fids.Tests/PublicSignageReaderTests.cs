using Aero.Fids.Application;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Application.Signages;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Signages;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Tests;

public class PublicSignageReaderTests
{
    private const string _tenantId = "LTBA";

    [Fact]
    public async Task Signage_that_starts_today_is_active_by_the_tenant_local_date_near_midnight()
    {
        var factory = new InMemoryFactory();
        await using (var seed = factory.Create(InMemoryFactory.ConnectionString))
        {
            seed.SignageImageSet.Add(SignageImage.Create("starts-dec-2", [1], "image/png", new DateOnly(2026, 12, 2), null, 1));
            seed.SignageImageSet.Add(SignageImage.Create("ended-dec-1", [1], "image/png", null, new DateOnly(2026, 12, 1), 2));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // 21:30 UTC on 1 Dec is 00:30 on 2 Dec in Zeta North.
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 1, 21, 30, 0, TimeSpan.Zero));
        var zones = new TenantTimeZones();
        zones.Set(_tenantId, "Africa/Nairobi");
        var reader = new PublicSignageReader(factory, new FakeTenantStore(), zones, clock);

        var active = await reader.GetActiveAsync(_tenantId, TestContext.Current.CancellationToken);

        Assert.Equal(["starts-dec-2"], active.Select(a => a.Name));
    }

    [Fact]
    public async Task Registry_loads_from_the_database_of_the_tenant_it_is_given()
    {
        // The registries are singletons, so they must not depend on a scoped ITenantContext.
        var factory = new InMemoryFactory();
        var registry = new StatusMappingRegistry(factory, new FakeTenantStore());

        await registry.GetMapperAsync(_tenantId, TestContext.Current.CancellationToken);

        Assert.Equal([InMemoryFactory.ConnectionString], factory.RequestedConnectionStrings);
    }

    [Fact]
    public async Task Registry_rejects_an_unknown_tenant()
    {
        var registry = new StatusMappingRegistry(new InMemoryFactory(), new FakeTenantStore());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => registry.GetMapperAsync("nope", TestContext.Current.CancellationToken));

        Assert.Contains("nope", ex.Message);
    }

    private sealed class InMemoryFactory : IFidsDbContextFactory
    {
        public const string ConnectionString = "Host=ltba;Database=fids";

        private readonly string _dbName = Guid.NewGuid().ToString();

        public List<string> RequestedConnectionStrings { get; } = [];

        public IFidsDbContext Create(string connectionString)
        {
            RequestedConnectionStrings.Add(connectionString);
            return new FidsDbContext(new DbContextOptionsBuilder<FidsDbContext>().UseInMemoryDatabase(_dbName).Options);
        }
    }

    private sealed class FakeTenantStore : ITenantStore
    {
        private static readonly TenantInfo _tenant = new(_tenantId, "Zeta Metro", "ZMA", true,
            [new TenantInterfaceInfo(TenantInterfaceSettingConst.FidsInterfaceCodeKey,
                [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.FidsConnectionStringKey, InMemoryFactory.ConnectionString)])]);

        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) =>
            Task.FromResult(string.Equals(tenantId, _tenantId, StringComparison.OrdinalIgnoreCase) ? _tenant : null);

        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TenantInfo>>([_tenant]);

        public void Invalidate() { }
    }
}
