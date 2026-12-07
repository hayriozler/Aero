using Aero.Scanner.Application.Flights;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Loads the flights of the window from the Flight API for each tenant that uses Aero Flight. A tenant that does not use it is never touched.
internal sealed class AeroFlightSyncWorker(
    AeroFlightTenantScopes scopes, AeroFlightLoader loader, ILogger<AeroFlightSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan _retryAfter = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Looked at again each round, so a tenant that gets the FLIGHT interface later is picked up without a restart.
                foreach (var tenantId in await scopes.EnabledTenantIdsAsync(stoppingToken))
                {
                    if (done.Contains(tenantId))
                        continue;
                    if (await SyncAsync(tenantId, stoppingToken))
                        done.Add(tenantId);
                    else
                        pending.Add(tenantId);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Reading the tenants for the Aero Flight sync failed.");
            }

            await Task.Delay(done.Count > 0 && pending.Count == 0 ? TimeSpan.FromMinutes(5) : _retryAfter, stoppingToken);
            pending.Clear();
        }
    }

    private async Task<bool> SyncAsync(string tenantId, CancellationToken ct)
    {
        try
        {
            var flights = await loader.LoadAsync(tenantId, ct);
            if (flights is null)
                return false;

            await using var scope = await scopes.CreateAsync(tenantId, ct) ?? throw new InvalidOperationException($"Tenant {tenantId} no longer uses Aero Flight.");
            await scope.ServiceProvider.GetRequiredService<IFlightSyncService>().ApplyAsync(flights, ct);
            logger.LogInformation("Loaded {Count} flights from Aero Flight for tenant {TenantId}.", flights.Count, tenantId);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Loading the flights of tenant {TenantId} from Aero Flight failed; it is tried again.", tenantId);
            return false;
        }
    }
}
