using Aero.Fids.Application;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Application.Signages;
using Aero.Fids.Domain.Signages;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Managers;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Tests;

public class PublicSignageReaderTests
{
    private const string Tenant = "LTBA";

    [Fact]
    public async Task Signage_that_starts_today_is_active_by_the_tenant_local_date_near_midnight()
    {
        var dbName = Guid.NewGuid().ToString();
        var factory = new InMemoryFactory(dbName);
        await using (var seed = factory.Create("x"))
        {
            seed.SignageImageSet.Add(SignageImage.Create("starts-dec-2", [1], "image/png", new DateOnly(2026, 12, 2), null, 1));
            seed.SignageImageSet.Add(SignageImage.Create("ended-dec-1", [1], "image/png", null, new DateOnly(2026, 12, 1), 2));
            await seed.SaveChangesAsync(default);
        }

        // 21:30 UTC on 1 Dec is 00:30 on 2 Dec in Istanbul.
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 1, 21, 30, 0, TimeSpan.Zero));
        var zones = new TenantTimeZones();
        zones.Set(Tenant, "Europe/Istanbul");
        var reader = new PublicSignageReader(factory, new FakeSettings(), zones, clock);

        var active = await reader.GetActiveAsync(Tenant, default);

        Assert.Equal(["starts-dec-2"], active.Select(a => a.Name));
    }

    private sealed class InMemoryFactory(string dbName) : IFidsDbContextFactory
    {
        public IFidsDbContext Create(string connectionString) =>
            new FidsDbContext(new DbContextOptionsBuilder<FidsDbContext>().UseInMemoryDatabase(dbName).Options);
    }

    private sealed class FakeSettings : IInterfaceSettingsManager
    {
        public Task<string?> FindAsync(string tenantId, string key, CancellationToken ct = default) => Task.FromResult<string?>("conn");
        public Task SetAsync(string tenantId, string key, string value, bool isEncrypted = true, CancellationToken ct = default) => Task.CompletedTask;
        public void Invalidate() { }
    }
}
