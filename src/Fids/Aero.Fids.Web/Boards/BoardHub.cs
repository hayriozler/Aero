using Aero.Fids.Application;
using Aero.Fids.Application.Clients;
using Aero.Fids.Application.DisplayClients;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Application.Settings;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Web.Endpoints.Boards;
using Aero.Fids.Web.ScreenDesigns;
using Microsoft.AspNetCore.SignalR;

namespace Aero.Fids.Web.Boards;

/// <summary>Which part of a bank's list a screen shows: Slot of the connected screens Live, for screen Position.</summary>
public sealed record BankSlot(int Position, int Slot, int Live);

public sealed class BoardHub(
    IConnectedClientsRegistry connectedClients, IDisplayClientRegistry displayClients,
    IFlightBoardStore store, IFlightBoardBootstrapper bootstrapper, IFieldMappingRegistry fieldMappings,
    IReferenceDataStore referenceData, IFlightApiSessions flightApi, ITenantTimeZones timeZones, ITenantTimeZoneLoader timeZoneLoader,
    IScreenDesignResolver screenDesigns, IRemarkStyleReader remarkColors,
    TimeProvider clock,
    ILogger<BoardHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var request = Context.GetHttpContext()?.Request;
        var tenantId = request?.Query["tenant"].ToString();
        var name = request?.Query["name"].ToString();

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(name))
        {
            await Clients.Caller.SendAsync("boardError", "Connect requires both 'tenant' and 'name' query parameters.", Context.ConnectionAborted);
            await base.OnConnectedAsync();
            return;
        }

        var display = await displayClients.FindByNameAsync(tenantId, name, Context.ConnectionAborted);
        if (display is not { IsActive: true })
        {
            var reason = display is null
                ? $"No display client named '{name}' is registered for tenant '{tenantId}'."
                : $"Display client '{name}' is registered but inactive.";
            await Clients.Caller.SendAsync("boardError", reason, Context.ConnectionAborted);
            await base.OnConnectedAsync();
            return;
        }

        // A bank is one display client shown on several screens; each screen says which one it is.
        int? screen = null;
        if (display.IsBank)
        {
            if (!int.TryParse(request?.Query["screen"].ToString(), out var position) || position < 1 || position > display.ScreenCount)
            {
                await Clients.Caller.SendAsync("boardError",
                    $"'{name}' is a bank of {display.ScreenCount} screens: add &screen=1 to &screen={display.ScreenCount} to say which one this is.",
                    Context.ConnectionAborted);
                await base.OnConnectedAsync();
                return;
            }

            screen = position;
        }

        var isResource = DisplayClientTypes.ResourceTypes.Contains(display.Type, StringComparer.OrdinalIgnoreCase);
        var groupName = isResource
            ? display.ResourceCode is { } code
                ? BoardGroups.NameForResource(tenantId, display.Type, code)
                : BoardGroups.NameForResourceOverview(tenantId, display.Type)
            : BoardGroups.NameForList(tenantId, display.Type);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        // Told when an admin changes which screen design the tenant's screens show.
        await Groups.AddToGroupAsync(Context.ConnectionId, BoardGroups.NameForTenant(tenantId));

        connectedClients.Register(Context.ConnectionId, new ConnectedClientInfo(
            tenantId, name, display.Type, display.Location, display.IsBank ? display.Name : null, screen, DateTimeOffset.UtcNow));

        // The screen's clock shows the airport's time, so the tenant time zone goes out first: from FIDS's own
        // settings, else from the Flight login.
        if (!timeZones.IsKnown(tenantId))
            await timeZoneLoader.LoadAsync(tenantId, Context.ConnectionAborted);
        if (!timeZones.IsKnown(tenantId))
            await flightApi.GetAsync(tenantId);
        if (!timeZones.IsKnown(tenantId))
            logger.LogWarning("Time zone of tenant {TenantId} is not known yet; screen {Name} shows UTC until it reconnects.", tenantId, name);

        var info = await DisplayInfoBuilder.BuildAsync(
            tenantId, display, screen, await DesignUrlAsync(tenantId, display.Type, display.ScreenDesignId),
            request?.Query["lang"].ToString(), referenceData, timeZones, remarkColors, clock, Context.ConnectionAborted);
        await Clients.Caller.SendAsync("displayInfo", info, Context.ConnectionAborted);
        if (display.IsBank)
            await PublishBankSlotsAsync(tenantId, display.Name);

        var snapshot = await BoardEndpoints.BuildBoardAsync(
            tenantId, display.Type, display.ResourceCode, store, bootstrapper, fieldMappings, Context.ConnectionAborted);
        await Clients.Caller.SendAsync("boardSnapshot", snapshot, Context.ConnectionAborted);

        await base.OnConnectedAsync();
    }

    // A screen keeps showing what it has if the design cannot be looked up: the board matters more than its look.
    private async Task<string?> DesignUrlAsync(string tenantId, string type, long? screenDesignId)
    {
        try
        {
            var design = await screenDesigns.ResolveAsync(tenantId, type, screenDesignId, Context.ConnectionAborted);
            return design is null ? null : ScreenDesignUrls.For(tenantId, design);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not look up the screen design of tenant {TenantId} for a {Type} screen.", tenantId, type);
            return null;
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var left = connectedClients.Unregister(Context.ConnectionId);
        if (left is { BankName: { } bank })
            await PublishBankSlotsAsync(left.TenantId, bank);
        await base.OnDisconnectedAsync(exception);
    }

    // A bank shows one long list across its screens, in order. Only the connected screens count: if screen 1 of 3
    // is down, screen 2 shows the first part of the list and screen 3 the second, so the earliest flights stay
    // visible. Two connections claiming the same position show the same part.
    private async Task PublishBankSlotsAsync(string tenantId, string bankName)
    {
        var screens = connectedClients.GetBankScreens(tenantId, bankName);
        var positions = screens.Select(s => s.Position).Distinct().Order().ToList();
        foreach (var (connectionId, position) in screens)
        {
            var slot = new BankSlot(position, positions.IndexOf(position) + 1, positions.Count);
            await Clients.Client(connectionId).SendAsync("bankSlot", slot);
        }
    }
}
