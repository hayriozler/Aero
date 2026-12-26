using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Web.Boards;
using Aero.Shared.Application.Tenancy;

namespace Aero.Fids.Web.BackgroundServices;

/// <summary>
/// Requests the reference data of tenants that have flights but no reference data yet (Flight did not answer when the service started), and
/// redraws their boards once it arrives. There is no periodic reload: the data is requested at start-up and by the "Request flight data"
/// button, and the Flight metadata change messages keep it current.
/// </summary>
internal sealed class ReferenceDataRefreshService(
    IReferenceDataStore referenceData, IFlightBoardStore flights, BoardPublisher publisher, TimeProvider clock,
    ILogger<ReferenceDataRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan _checkEvery = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_checkEvery, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var tenantId in flights.Tenants.Where(t => !referenceData.IsLoaded(t)).ToList())
            {
                using var tenantScope = logger.BeginTenantScope(tenantId);
                try
                {
                    if (await referenceData.EnsureLoadedAsync(tenantId, stoppingToken))
                        await publisher.RefreshNamesAsync(tenantId, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Reference data request failed for tenant {TenantId}.", tenantId);
                }
            }
        }
    }
}
