using Aero.Fids.Application.Flights;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;


namespace Aero.Fids.Web.BackgroundServices;

internal sealed class EagerBoardBootstrapper(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, ILogger<EagerBoardBootstrapper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tenants = await tenantStore.GetActiveTenantsAsync(stoppingToken);
        foreach (var tenant in tenants)
        {
            using var tenantScope = logger.BeginTenantScope(tenant.Id);
            foreach (var flightType in new[] { FlightTypes.Arrival, FlightTypes.Departure })
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var bootstrapper = scope.ServiceProvider.GetRequiredService<IFlightBoardBootstrapper>();
                    await bootstrapper.EnsureBootstrappedAsync(tenant.Id, flightType, stoppingToken);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Eager bootstrap failed for tenant {TenantId}, flight type {FlightType}.", tenant.Id, flightType);
                }
            }
        }
    }
}
