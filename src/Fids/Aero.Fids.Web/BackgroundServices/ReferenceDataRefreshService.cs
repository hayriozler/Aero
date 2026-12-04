using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Web.Boards;
using Aero.Shared.Application.Tenancy;

namespace Aero.Fids.Web.BackgroundServices;

/// <summary>
/// Loads reference data for tenants that have flights but no reference data yet (the Flight API was down when
/// their boards loaded), and reloads every tenant once a day in case a change message was missed. Boards are
/// redrawn when names change.
/// </summary>
internal sealed class ReferenceDataRefreshService(
    IReferenceDataStore referenceData, IFlightBoardStore flights, BoardPublisher publisher, TimeProvider clock,
    ILogger<ReferenceDataRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan _checkEvery = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _reloadEvery = TimeSpan.FromHours(24);

    private readonly Dictionary<string, DateTimeOffset> _loadedAt = [with(StringComparer.OrdinalIgnoreCase)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_checkEvery, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var tenantId in flights.Tenants.Union(referenceData.LoadedTenants, StringComparer.OrdinalIgnoreCase))
            {
                using var tenantScope = logger.BeginTenantScope(tenantId);
                try
                {
                    await RefreshAsync(tenantId, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Reference data refresh failed for tenant {TenantId}.", tenantId);
                }
            }
        }
    }

    private async Task RefreshAsync(string tenantId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!referenceData.IsLoaded(tenantId))
        {
            if (!await referenceData.EnsureLoadedAsync(tenantId, ct))
                return;
        }
        else if (!_loadedAt.TryGetValue(tenantId, out var loadedAt))
        {
            // Loaded by a screen or the board load; start its daily clock now.
            _loadedAt[tenantId] = now;
            await publisher.RefreshNamesAsync(tenantId, ct);
            return;
        }
        else if (now - loadedAt < _reloadEvery || !await referenceData.ReloadAsync(tenantId, ct))
        {
            return;
        }

        _loadedAt[tenantId] = now;
        await publisher.RefreshNamesAsync(tenantId, ct);
    }
}
