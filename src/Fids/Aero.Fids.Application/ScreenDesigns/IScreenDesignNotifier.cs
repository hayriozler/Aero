namespace Aero.Fids.Application.ScreenDesigns;

// Tells a tenant's connected screens that the design they should show may have changed, so each one asks the
// server again and reloads if it now gets another design or version.
public interface IScreenDesignNotifier
{
    Task DesignsChangedAsync(string tenantId, CancellationToken ct);
}
