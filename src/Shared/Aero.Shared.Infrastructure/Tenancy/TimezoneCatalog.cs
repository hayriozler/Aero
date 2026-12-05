using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Tenancy;

// The list only changes when the tenant migrations run, so it is read once an hour at most.
public sealed class TimezoneCatalog(IDbContextFactory<TenantDbContext> contextFactory, TimeProvider clock) : ITimezoneCatalog
{
    private static readonly TimeSpan _cacheTtl = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<TimezoneResponse> _cache = [];
    private HashSet<string> _codes = [];
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<TimezoneResponse>> ListAsync(CancellationToken ct = default)
    {
        await EnsureLoadedAsync(ct);
        return _cache;
    }

    public async Task<bool> ExistsAsync(string code, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(ct);
        return _codes.Contains(code);
    }

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (clock.GetUtcNow() - _loadedAt < _cacheTtl)
            return;

        await _gate.WaitAsync(ct);
        try
        {
            if (clock.GetUtcNow() - _loadedAt < _cacheTtl)
                return;

            await using var db = await contextFactory.CreateDbContextAsync(ct);
            var zones = await db.TimezoneSet.AsNoTracking()
                .OrderBy(t => t.Code)
                .Select(t => new TimezoneResponse(t.Code, t.Description))
                .ToListAsync(ct);
            _codes = new HashSet<string>(zones.Select(z => z.Code), StringComparer.OrdinalIgnoreCase);
            _cache = zones;
            _loadedAt = clock.GetUtcNow();
        }
        finally
        {
            _gate.Release();
        }
    }
}
