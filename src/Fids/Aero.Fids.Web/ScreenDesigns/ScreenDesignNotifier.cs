using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Web.Boards;
using Microsoft.AspNetCore.SignalR;

namespace Aero.Fids.Web.ScreenDesigns;

// Every screen of a tenant hears it; the SDK asks /api/screens/resolve and reloads only if its design changed.
public sealed class ScreenDesignNotifier(IHubContext<BoardHub> hub) : IScreenDesignNotifier
{
    public Task DesignsChangedAsync(string tenantId, CancellationToken ct) =>
        hub.Clients.Group(BoardGroups.NameForTenant(tenantId)).SendAsync("designChanged", ct);
}
