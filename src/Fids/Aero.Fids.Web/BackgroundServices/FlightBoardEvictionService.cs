using Aero.Fids.Application.Flights;
using Aero.Fids.Web.Boards;

namespace Aero.Fids.Web.BackgroundServices;

/// <summary>
/// Periodically removes flights that are past their landed/departed grace window or on an earlier day, so the
/// store does not grow without limit and connected screens stop showing them.
/// </summary>
internal sealed class FlightBoardEvictionService(
    IFlightBoardStore store, BoardPublisher publisher, TimeProvider clock, ILogger<FlightBoardEvictionService> logger) : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    foreach (var tenant in store.Evict().GroupBy(e => e.TenantId))
                        await publisher.PublishRemovedAsync(tenant.Key, [.. tenant.Select(e => e.Flight)], stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Evicting stale flights from the boards failed; it is retried on the next tick.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
