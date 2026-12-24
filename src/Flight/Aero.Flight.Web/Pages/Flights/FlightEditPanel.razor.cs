using Aero.Flight.Contracts.Responses.Flights;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Web.Services.Identity;
using Aero.Flight.Web.Services.Flights;
using Aero.Flight.Web.Services.Metadatas;
using Aero.Shared.Application.Managers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;
using System.Text.Json;

namespace Aero.Flight.Web.Pages.Flights;

public partial class FlightEditPanel : IAsyncDisposable
{
    [Inject]
    private PermissionsState Perms { get; set; } = null!;

    private bool _canUpdate;
    private bool _canDelete;

    protected override async Task OnInitializedAsync()
    {
        var permissions = await Perms.GetAsync();
        _canUpdate = permissions.Contains(FlightPermissions.FlightUpdate);
        _canDelete = permissions.Contains(FlightPermissions.FlightDelete);
    }

    [Inject]
    private IJSRuntime JsRuntime { get; set; } = null!;

    private const string _resourcesGridElementId = "flight-resources-grid";
    private const string _resourcesGridHandleElementId = "flight-resources-grid-handle";
    private const string _resourcesGridHeightStorageKey = "aeroflight.flight-resources-grid-height";
    private const int _resourcesGridDefaultHeightPx = 420;
    private const int _resourcesGridMinHeightPx = 220;

    // overflow:hidden (not auto) — the inner MudTable does its own internal scrolling once
    // Height/FixedHeader are set on it, so this box itself must never grow a scrollbar of its own.
    private static string ResourcesGridStyle =>
        $"height:{_resourcesGridDefaultHeightPx}px; min-height:{_resourcesGridMinHeightPx}px; overflow:hidden; display:flex; flex-direction:column;";

    // Full-width bar instead of the browser's tiny native resize-corner grip (easy to miss once a
    // real scrollbar occupies that same corner) — same drag-handle pattern as resizableDrawer.js.
    private const string _resourcesGridHandleStyle =
        "height:10px; margin-top:2px; display:flex; align-items:center; justify-content:center; cursor:ns-resize;";

    private bool _resourcesGridAttached;

    [CascadingParameter]
    private Task<AuthenticationState>? AuthState { get; set; }

    [Parameter]
    public string? Direction { get; set; }

    [Parameter]
    public long? Id { get; set; }

    [Parameter]
    public EventCallback OnClose { get; set; }

    [Parameter]
    public EventCallback OnDeleted { get; set; }

    [Parameter]
    public EventCallback OnLinkChanged { get; set; }

    [Parameter]
    public EventCallback<(string Direction, long Id)> OnNavigateToLinked { get; set; }

    [Parameter]
    public bool HasPrevious { get; set; }

    [Parameter]
    public bool HasNext { get; set; }

    [Parameter]
    public EventCallback OnPrevious { get; set; }

    [Parameter]
    public EventCallback OnNext { get; set; }

    private MudForm _form = null!;
    private readonly DetailEditModel _model = new();
    private TimeZoneInfo _timeZoneManager = TimeZoneInfo.Utc;
    private string _dateFormat = DateTimeFormatter.DefaultDateFormat;

    private bool _isArrival;
    private bool _loading = true;
    private bool _refreshing;
    private bool _notFound;
    private bool _saving;
    private bool _deleting;

    private string? _loadedDirection;
    private long? _loadedId;

    private ArrivalFlightDetail? _arrival;
    private DepartureFlightDetail? _departure;

    private string? _title;
    private DateOnly _flightDate;
    private long? _linkedFlightId;
    private string _storedStatus = "";
    private List<MetadataOption> _countryTypes = [];
    private List<MetadataOption> _flightTypes = [];
    private List<FlightStatusOption> _flightStatuses = [];
    private List<MetadataOption> _terminals = [];
    private IReadOnlyDictionary<string, string> _statusColors = new Dictionary<string, string>();

    // The stored status, so picking INV in the list does not lock the panel before the save.
    private bool IsBilled => BilledFlight.Is(_storedStatus);

    private bool IsLocked => IsBilled || !_canUpdate || _flightStatuses.Any(s =>
        string.Equals(s.Code, _model.StatusCode, StringComparison.OrdinalIgnoreCase) && !s.IsUpdatable);

    private string GateResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/gates";
    private string BeltResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/{(_isArrival ? "arrivalbelts" : "departurebelts")}";
    private string CounterResourceRoute => $"/api/flights/departures/{Id}/counters";
    private string ParkPositionResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/parkpositions";
    private string BeltMetadataRoute => MetadataCatalog.RouteOf(_isArrival ? "arrivalbelts" : "departurebelts");
    private static string GateStatusMetadataRoute => MetadataCatalog.RouteOf("gatestatuses");
    private string BeltStatusMetadataRoute => MetadataCatalog.RouteOf(_isArrival ? "arrivalbeltstatuses" : "departurebeltstatuses");
    private string CodeShareResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/codeshares";
    private string DelayResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/delays";
    private string MovementMessageResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/movement-messages";
    private string ServiceResourceRoute => $"/api/flights/{(_isArrival ? "arrivals" : "departures")}/{Id}/services";

    protected override async Task OnParametersSetAsync()
    {
        if (Direction is null || Id is null)
        {
            _loadedDirection = null;
            _loadedId = null;
            return;
        }

        if (string.Equals(_loadedDirection, Direction, StringComparison.OrdinalIgnoreCase) && _loadedId == Id)
            return;

        _loadedDirection = Direction;
        _loadedId = Id;
        _resourcesGridAttached = false;

        if (AuthState is not null)
        {
            var state = await AuthState;
            _timeZoneManager = TimeZoneManager.Resolve(state.User);
            _dateFormat = DateTimeFormatter.ResolveDateFormat(state.User);
        }

        _isArrival = string.Equals(Direction, "arrival", StringComparison.OrdinalIgnoreCase);
        var isDeparture = string.Equals(Direction, "departure", StringComparison.OrdinalIgnoreCase);
        if (!_isArrival && !isDeparture)
        {
            _loading = false;
            _notFound = true;
            return;
        }

        await LoadCountryTypesAsync();
        await LoadFlightTypesAsync();
        await LoadFlightStatusesAsync();
        await LoadStatusColorsAsync();
        await LoadTerminalsAsync();
        await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The Resources tab's grid container renders inside a @key'd subtree that's torn down and
        // rebuilt on every flight switch, so re-attach until the element actually shows up in the DOM.
        if (_resourcesGridAttached || Direction is null || Id is null)
            return;

        try
        {
            _resourcesGridAttached = await JsRuntime.InvokeAsync<bool>(
                "resizableGrid.init", _resourcesGridElementId, _resourcesGridHandleElementId, _resourcesGridHeightStorageKey, _resourcesGridMinHeightPx);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await JsRuntime.InvokeVoidAsync("resizableGrid.dispose", _resourcesGridElementId);
            GC.SuppressFinalize(this);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException)
        {
        }
    }

    private async Task LoadStatusColorsAsync()
    {
        try
        {
            _statusColors = await Flights.GetFlightStatusColorsAsync();
        }
        catch (Exception)
        {
            // Non-critical — StatusColor() falls back to Color.Success if this stays empty.
        }
    }

    private async Task LoadTerminalsAsync()
    {
        try
        {
            _terminals = await LoadMetadataOptionsAsync(MetadataCatalog.RouteOf("terminals"));
        }
        catch (Exception)
        {
            Snackbar.Add("Could not load Terminal options.", Severity.Warning);
        }
    }

    // Aircraft (~28k rows): the dropdown lists every match and draws only the rows in view (see VirtualCodeSelect).
    private Task<IEnumerable<string>> SearchAircraftAsync(string search, CancellationToken ct) => SearchCodesAsync(MetadataCatalog.RouteOf("aircraft"), search, ct);
    private Task<IEnumerable<string>> SearchAircraftTypesAsync(string search, CancellationToken ct) => SearchCodesAsync(MetadataCatalog.RouteOf("aircrafttypes"), search, ct);

    // Origin/Destination and Divert all pick from the same airports list and share the same
    // code -> "Code — Name" label lookup, unlike the plain-code SearchCodesAsync above.
    private readonly Dictionary<string, string> _airportLabels = [];

    private Task<IEnumerable<string>> SearchAirportsAsync(string search, CancellationToken ct) =>
        MetadataCodeSearch.SearchWithLabelsAsync(MetadataData, MetadataCatalog.RouteOf("airports"), search, _airportLabels, ct);

    private async Task<IEnumerable<string>> SearchCodesAsync(string route, string search, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
            return [];

        try
        {
            // Every match, no row limit: the dropdown draws only the rows in view.
            return CodeSearch.Find(await MetadataData.GetAllAsync(route, ct), search);
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    private async Task LoadCountryTypesAsync()
    {
        try
        {
            _countryTypes = await LoadMetadataOptionsAsync(MetadataCatalog.RouteOf("country-types"));
        }
        catch (Exception)
        {
            Snackbar.Add("Could not load International/Domestic options.", Severity.Warning);
        }
    }

    private async Task LoadFlightStatusesAsync()
    {
        try
        {
            var rows = await MetadataData.GetAllAsync(MetadataCatalog.RouteOf("flightstatuses"));
            var options = new List<FlightStatusOption>();
            foreach (var row in rows)
            {
                if (!row.TryGetValue("code", out var codeElement) || codeElement.ValueKind != JsonValueKind.String)
                    continue;

                var code = codeElement.GetString();
                if (string.IsNullOrWhiteSpace(code))
                    continue;

                var label = code;
                if (row.TryGetValue("description", out var descriptionElement) && descriptionElement.ValueKind == JsonValueKind.String)
                {
                    var description = descriptionElement.GetString();
                    if (!string.IsNullOrWhiteSpace(description))
                        label = $"{code} — {description}";
                }

                var isUpdatable = row.TryGetValue("isUpdatable", out var isUpdatableElement)
                    && isUpdatableElement.ValueKind == JsonValueKind.True;

                options.Add(new FlightStatusOption(code, label, isUpdatable));
            }

            _flightStatuses = options;
        }
        catch (Exception)
        {
            Snackbar.Add("Could not load Status options.", Severity.Warning);
        }
    }

    private async Task LoadFlightTypesAsync()
    {
        try
        {
            _flightTypes = await LoadMetadataOptionsAsync(MetadataCatalog.RouteOf("flighttypes"));
        }
        catch (Exception)
        {
            Snackbar.Add("Could not load Flight Type options.", Severity.Warning);
        }
    }

    private async Task<List<MetadataOption>> LoadMetadataOptionsAsync(string route)
    {
        var rows = await MetadataData.GetAllAsync(route);
        var options = new List<MetadataOption>();
        foreach (var row in rows)
        {
            if (!row.TryGetValue("code", out var codeElement) || codeElement.ValueKind != JsonValueKind.String)
                continue;

            var code = codeElement.GetString();
            if (string.IsNullOrWhiteSpace(code))
                continue;

            var label = code;
            if (row.TryGetValue("description", out var descriptionElement) && descriptionElement.ValueKind == JsonValueKind.String)
            {
                var description = descriptionElement.GetString();
                if (!string.IsNullOrWhiteSpace(description))
                    label = $"{code} — {description}";
            }

            options.Add(new MetadataOption(code, label));
        }

        return options;
    }
}
