using Aero.Fids.Application;
using Aero.Fids.Application.Flights;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;


namespace Aero.Fids.Web.BackgroundServices;

internal sealed class EagerBoardBootstrapper(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, ITenantTimeZoneLoader timeZoneLoader,
    ILogger<EagerBoardBootstrapper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tenants = await tenantStore.GetActiveTenantsAsync(stoppingToken);
        foreach (var tenant in tenants)
        {
            using var tenantScope = logger.BeginTenantScope(tenant.Id);
            // "Today" on the boards and signage needs the tenant's time zone before the first screen connects.
            try
            {
                if (!await timeZoneLoader.LoadAsync(tenant.Id, stoppingToken))
                    logger.LogWarning("Tenant {TenantId} has no {Key} FIDS setting; using the time zone the Flight API reports.", tenant.Id, FidsSettingKeys.TimeZone);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not read the time zone of tenant {TenantId}.", tenant.Id);
            }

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
