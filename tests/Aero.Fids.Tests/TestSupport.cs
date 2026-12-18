using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Tests;

internal sealed class FakeClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal static class Flights
{
    public static FidsFlight Make(
        long id, string flightType = FlightTypes.Arrival, string status = InternalFlightStatuses.Scheduled,
        DateOnly? flightDate = null, DateTimeOffset? scheduled = null, DateTimeOffset? estimated = null,
        IReadOnlyList<FidsResource>? resources = null)
    {
        var sched = scheduled ?? new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        return new FidsFlight(
            id, flightType, [new FidsFlightDesignator("ZA", id.ToString())],
            flightDate ?? DateOnly.FromDateTime(sched.UtcDateTime), status, sched, "00:00", estimated, null, null, "ZMB", resources ?? []);
    }
}

// One in-memory FIDS database per instance, whatever connection string is asked for.
internal sealed class InMemoryFidsFactory : IFidsDbContextFactory
{
    public const string ConnectionString = "Host=ltba;Database=fids";

    private readonly string _dbName = Guid.NewGuid().ToString();

    public IFidsDbContext Create(string connectionString) =>
        new FidsDbContext(new DbContextOptionsBuilder<FidsDbContext>().UseInMemoryDatabase(_dbName).Options);
}

// The single tenant LTBA, with a FIDS database.
internal sealed class FakeFidsTenantStore : ITenantStore
{
    public const string TenantId = "LTBA";

    private static readonly TenantInfo _tenant = new(TenantId, "Zeta Metro", "ZMA", true,
        [new TenantInterfaceInfo(TenantInterfaceSettingConst.FidsInterfaceCodeKey,
            [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.FidsConnectionStringKey, InMemoryFidsFactory.ConnectionString)])]);

    public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) =>
        Task.FromResult(string.Equals(tenantId, TenantId, StringComparison.OrdinalIgnoreCase) ? _tenant : null);

    public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TenantInfo>>([_tenant]);

    public void Invalidate() { }
}
