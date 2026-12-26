using Aero.Scanner.Application.Flights;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Loads the flights of the window from Aero Flight (a dataset request over RabbitMQ) once for each tenant that uses it, when the
// service starts. There is no periodic re-sync: later changes come from the live updates. A request that failed with a retryable
// error is tried again after 30 seconds; a tenant that does not use Aero Flight is never touched.
internal sealed class AeroFlightSyncWorker(
    AeroFlightTenantScopes scopes, AeroFlightLoader loader, LiveFlightChanges live, ILogger<AeroFlightSyncWorker> logger) : BackgroundService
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
                logger.LogError(ex, "Reading the tenants for the Aero Flight load failed.");
            }

            await Task.Delay(done.Count > 0 && pending.Count == 0 ? TimeSpan.FromMinutes(5) : _retryAfter, stoppingToken);
            pending.Clear();
        }
    }

    // True when the tenant needs no further attempt: loaded, or refused by Flight for a reason that asking again does not change.
    private async Task<bool> SyncAsync(string tenantId, CancellationToken ct)
    {
        try
        {
            var load = await loader.LoadAsync(tenantId, ct);
            if (load.Flights is null)
            {
                if (!load.Retry)
                    logger.LogError("Flight refused the dataset request of tenant {TenantId} ({Code}); it is not repeated until the service restarts.", tenantId, load.Error);
                return !load.Retry;
            }

            // The answer is a snapshot from before now: a flight a live update touched since the request is newer there.
            var flights = load.Flights
                .Where(f => !live.ChangedSince(tenantId, f.Direction, f.RemoteId, load.RequestedAt))
                .ToList();

            await using var scope = await scopes.CreateAsync(tenantId, ct) ?? throw new InvalidOperationException($"Tenant {tenantId} no longer uses Aero Flight.");
            await scope.ServiceProvider.GetRequiredService<IFlightSyncService>().ApplyAsync(flights, ct);
            logger.LogInformation("Loaded {Count} flights from Aero Flight for tenant {TenantId} ({Skipped} left to the live updates).",
                flights.Count, tenantId, load.Flights.Count - flights.Count);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Loading the flights of tenant {TenantId} from Aero Flight failed; it is tried again.", tenantId);
            return false;
        }
    }
}
