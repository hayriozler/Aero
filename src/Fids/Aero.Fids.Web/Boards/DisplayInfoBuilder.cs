using Aero.Fids.Application;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Settings;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Settings;

namespace Aero.Fids.Web.Boards;

// The displayInfo a screen gets first: for the hub, and for the admin page's live sample data.
internal static class DisplayInfoBuilder
{
    public static async Task<DisplayInfo> BuildAsync(
        string tenantId, DisplayClient display, int? screen, string? designUrl, ScreenLanguageChoice language,
        IReferenceDataStore referenceData, ITenantTimeZones timeZones, IRemarkStyleReader remarkColors, TimeProvider clock, CancellationToken ct)
    {
        await referenceData.EnsureLoadedAsync(tenantId, ct);
        var reference = referenceData.Get(tenantId);
        var terminalCode = reference.FindResource(display.Type, display.ResourceCode)?.TerminalCode;
        var zone = timeZones.Get(tenantId);
        return new DisplayInfo(
            display.Name, display.Type, display.ResourceCode, display.Location, display.IsBank ? display.Name : null, screen, display.ScreenCount,
            TenantLocalTime.IanaId(zone), TenantLocalTime.UtcOffsetMinutes(clock.GetUtcNow(), zone),
            terminalCode, reference.FindTerminal(terminalCode)?.Description,
            designUrl, await remarkColors.GetAsync(tenantId, ct), language.Texts, language.Language, language.RightToLeft,
            await remarkColors.GetRouteRotationSecondsAsync(tenantId, ct));
    }
}
