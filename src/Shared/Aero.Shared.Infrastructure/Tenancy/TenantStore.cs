using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Shared.Infrastructure.Tenancy;

public sealed class TenantStore(
    IDbContextFactory<TenantDbContext> tenantDbContextFactory,
    IStringProtector protector,
    TimeProvider clock,
    ILogger<TenantStore> logger) : ITenantStore
{
    private static readonly TimeSpan _cacheTtl = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, TenantInfo> _cache = [with(StringComparer.OrdinalIgnoreCase)];
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public async Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default)
        => (await GetSnapshotAsync(ct)).GetValueOrDefault(tenantId);

    public async Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default)
        => [.. (await GetSnapshotAsync(ct)).Values.Where(t => t.IsActive)];
    public void Invalidate() => _loadedAt = DateTimeOffset.MinValue;

    private async Task<Dictionary<string, TenantInfo>> GetSnapshotAsync(CancellationToken ct)
    {
        if (clock.GetUtcNow() - _loadedAt < _cacheTtl)
            return _cache;

        await _gate.WaitAsync(ct);
        try
        {
            if (clock.GetUtcNow() - _loadedAt < _cacheTtl)
                return _cache;

            await using var tenantDbContext = await tenantDbContextFactory.CreateDbContextAsync(ct);
            var rows = await tenantDbContext.TenantSet.AsNoTracking()
                .LeftJoin(tenantDbContext.TenantInterfaceSet, t => t.Id, ti => ti.TenantId,
                    (t, ti) => new { Tenant = t, Interface = ti })
                .LeftJoin(tenantDbContext.TenantInterfaceSettingSet, x => x.Tenant.Id, s => s.TenantId,
                    (x, s) => new { x.Tenant, x.Interface, Setting = s })
                .ToListAsync(ct);

            var map = new Dictionary<string, TenantInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var tenantRows in rows.GroupBy(r => r.Tenant.Id))
            {
                var tenant = tenantRows.First().Tenant;
                try
                {
                    // The join repeats every setting for every interface of the tenant; a setting belongs to the
                    // interface whose code prefixes its key (FLIGHT.ConnectionString -> FLIGHT).
                    var settings = tenantRows.Where(r => r.Setting is not null)
                        .Select(r => r.Setting!).DistinctBy(s => s.Key).ToList();
                    var interfaces = tenantRows.Where(r => r.Interface is not null)
                        .Select(r => r.Interface!).DistinctBy(i => i.InterfaceCode)
                        .Where(i => i.IsEnabled)
                        .Select(i => new TenantInterfaceInfo(i.InterfaceCode, [.. settings
                            .Where(s => s.Key.StartsWith(i.InterfaceCode + ".", StringComparison.OrdinalIgnoreCase))
                            .Select(s => new TenantInterfaceSettingInfo(
                                s.Key, s.IsEncrypted ? protector.Unprotect(s.Value) : s.Value, s.IsEncrypted))]))
                        .ToList();

                    var homeAirport = settings.FirstOrDefault(s => s.Key == TenantInterfaceSettingConst.FlightHomeAirportKey)?.Value
                        ?? settings.FirstOrDefault(s => s.Key == TenantInterfaceSettingConst.TextParserHomeAirportKey)?.Value
                        ?? string.Empty;

                    map[tenant.Id] = new TenantInfo(tenant.Id, tenant.Name, homeAirport, tenant.IsActive, interfaces);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to read the settings of tenant {TenantId}; skipping.", tenant.Id);
                }
            }

            _cache = map;
            _loadedAt = clock.GetUtcNow();
            return _cache;
        }
        finally
        {
            _gate.Release();
        }
    }
}
