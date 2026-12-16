using Aero.Fids.Application.Flights;

namespace Aero.Fids.Web.Boards;

/// <summary>Reloads a tenant's boards from the Flight API and sends the result to its connected screens.</summary>
internal sealed class BoardReloader(IFlightBoardBootstrapper bootstrapper, BoardPublisher publisher)
{
    public async Task<BoardReloadResult> ReloadAsync(string tenantId, CancellationToken ct)
    {
        var result = await bootstrapper.ReloadAsync(tenantId, ct);
        if (result.Error is null)
            await publisher.PublishAllAsync(tenantId, ct, result.Previous);
        else if (result.ReferenceRefreshed)
            await publisher.RefreshNamesAsync(tenantId, ct);
        return result;
    }
}
