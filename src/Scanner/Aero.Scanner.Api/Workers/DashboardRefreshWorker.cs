using Aero.Scanner.Application.Dashboard;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Application.Tenancy;

namespace Aero.Scanner.Api.Workers;

/// <summary>
/// Keeps the dashboard data current for every active tenant: flight statuses from check-in and gate, and the reconciliation counts from
/// the bags. It runs on its own timer, independent of the data exchange and of anyone having the dashboard open.
/// </summary>
internal sealed class DashboardRefreshWorker(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, IConfiguration configuration, ILogger<DashboardRefreshWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, configuration.GetValue("Dashboard:RefreshSeconds", 30)));

        // Let the host finish starting (and the migrations' data be there) before the first round.
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        using var timer = new PeriodicTimer(interval);
        do
        {
            await RefreshAllTenantsAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RefreshAllTenantsAsync(CancellationToken ct)
    {
        IReadOnlyList<TenantInfo> tenants;
        try
        {
            tenants = await tenantStore.GetActiveTenantsAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Reading the tenants for the dashboard refresh failed.");
            return;
        }

        foreach (var tenant in tenants)
        {
            try
            {
                // A scope per tenant, with the tenant resolved the way a request would have it, so the DbContext points at its database.
                await using var scope = scopeFactory.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);

                var result = await scope.ServiceProvider.GetRequiredService<IDashboardRefreshService>().RefreshAsync(ct);
                if (result.StatusesChanged > 0 || result.ReconciliationsWritten > 0)
                    logger.LogInformation(
                        "Dashboard refreshed for tenant {TenantId}: {Flights} flights, {Statuses} statuses changed, {Recons} reconciliations written.",
                        tenant.Id, result.FlightsInWindow, result.StatusesChanged, result.ReconciliationsWritten);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Refreshing the dashboard of tenant {TenantId} failed; it is tried again next round.", tenant.Id);
            }
        }
    }
}
