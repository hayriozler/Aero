using Aero.Fids.Application.Languages;

namespace Aero.Fids.Web.BackgroundServices;

// Looks every second whether it is time for another language, so a screen is at most that late.
internal sealed class LanguageRotationService(LanguageRotator rotator, TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await rotator.TickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // The host is stopping.
        }
    }
}
