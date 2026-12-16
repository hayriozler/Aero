using Aero.Fids.Application.Clients;
using Microsoft.AspNetCore.SignalR;

namespace Aero.Fids.Web.Boards;

/// <summary>
/// Tells connected screens of one tenant to load their page again (the SDK does it on "reloadScreen"). The device is
/// not restarted, and a screen that is not connected hears nothing.
/// </summary>
public sealed class ScreenRestarter(IHubContext<BoardHub> hub, IConnectedClientsRegistry connectedClients)
{
    /// <summary>
    /// Restarts the screens of the display client <paramref name="name"/>, only the one at bank position
    /// <paramref name="screen"/> when given (a single screen is position 1), or every screen without a name.
    /// Returns how many connections were told.
    /// </summary>
    public async Task<int> RestartAsync(string tenantId, string? name, int? screen, CancellationToken ct)
    {
        List<string> targets = [.. connectedClients.GetConnections(tenantId)
            .Where(c => name is null || string.Equals(c.Info.Name, name, StringComparison.OrdinalIgnoreCase))
            .Where(c => screen is null || (c.Info.BankPosition ?? 1) == screen)
            .Select(c => c.ConnectionId)];
        if (targets.Count > 0)
            await hub.Clients.Clients(targets).SendAsync("reloadScreen", ct);
        return targets.Count;
    }
}
