using System.Windows.Input;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;

namespace Aero.Scanner.Mobile.ViewModels;

/// <summary>A departure flight in the picker. ToString is what the native Picker shows.</summary>
public sealed class FlightChoice(int id, string label)
{
    public int Id { get; } = id;
    public string Label { get; } = label;
    public override string ToString() => Label;

    /// <summary>The one-line text for a flight, used in the picker and in the flight menu header.</summary>
    public static string Describe(DepartureFlightDto f) =>
        $"{f.AirlineCode}{f.FlightNumber}  {f.FlightIataDate}  {f.Destination}  {f.OperationDateTime.ToLocalTime():HH:mm}";
}

/// <summary>A predefined reason (system configuration <c>FORCE_REASON.*</c>). ToString is what the Picker shows.</summary>
public sealed class ReasonChoice(string code, string text)
{
    public string Code { get; } = code;
    public string Text { get; } = text;
    public override string ToString() => Text;
}

/// <summary>
/// The button under the grid of a query page: it acts on the selected row (for example unload a bag).
/// <paramref name="Execute"/> gets the api, the row, the reason code (null unless <paramref name="NeedsReason"/>), the flight id and
/// returns the text to show when it worked.
/// </summary>
public sealed record GridAction(
    string Label,
    Func<object, string> Describe,
    bool NeedsReason,
    Func<ApiClient, object, string?, int, CancellationToken, Task<ApiResult<string>>> Execute);

/// <summary>
/// Drives a <see cref="Pages.GridPage"/>: loads rows from the API and keeps the busy / error / empty state.
/// <list type="bullet">
///   <item>List pages load when they appear (<see cref="For{T}"/>).</item>
///   <item>Query pages have a text box and load when the user searches, by typing or scanning (<see cref="Query{T}"/>).</item>
///   <item>Flight pages show a flight picker, or are opened for one flight (<see cref="SetFlight"/>) and then hide it.</item>
///   <item>A query page may carry a <see cref="GridAction"/> that acts on the tapped row.</item>
/// </list>
/// </summary>
public sealed class GridViewModel : BaseViewModel
{
    private const string _forceReasonPrefix = "FORCE_REASON.";

    private readonly ApiClient _api;
    private readonly Func<ApiClient, int, string, CancellationToken, Task<ApiResult<IReadOnlyList<object>>>> _load;
    private readonly GridAction? _action;
    private CancellationTokenSource? _cts;
    private bool _reasonsLoaded;
    private int _fixedFlightId;

    private GridViewModel(
        string title, ApiClient api, bool usesFlight, string? queryPlaceholder, GridAction? action,
        Func<ApiClient, int, string, CancellationToken, Task<ApiResult<IReadOnlyList<object>>>> load)
    {
        PageTitle = title;
        UsesFlight = usesFlight;
        QueryPlaceholder = queryPlaceholder;
        _api = api;
        _action = action;
        _load = load;
        RefreshCommand = new Command(async () => await RefreshAsync());
        SearchCommand = new Command(async () => await LoadRowsAsync());
        ExecuteActionCommand = new Command(async () => await ExecuteActionAsync());
        BackCommand = new Command(async () => await Shell.Current.GoToAsync(".."));
    }

    /// <summary>A list page. <paramref name="load"/> gets the picked flight id (0 when the page has no flight).</summary>
    public static GridViewModel For<T>(
        string title, ApiClient api, bool needsFlight,
        Func<ApiClient, int, CancellationToken, Task<ApiResult<List<T>>>> load) where T : class =>
        new(title, api, needsFlight, null, null, Adapt<T>((a, flightId, _, ct) => load(a, flightId, ct)));

    /// <summary>
    /// A query page. <paramref name="load"/> gets the flight id (0 when none) and the text the user typed or scanned.
    /// </summary>
    public static GridViewModel Query<T>(
        string title, ApiClient api, string placeholder, bool flightScoped,
        Func<ApiClient, int, string, CancellationToken, Task<ApiResult<List<T>>>> load,
        GridAction? action = null) where T : class =>
        new(title, api, flightScoped, placeholder, action, Adapt(load));

    private static Func<ApiClient, int, string, CancellationToken, Task<ApiResult<IReadOnlyList<object>>>> Adapt<T>(
        Func<ApiClient, int, string, CancellationToken, Task<ApiResult<List<T>>>> load) where T : class =>
        async (a, flightId, query, ct) =>
        {
            var result = await load(a, flightId, query, ct);
            return result.Success
                ? ApiResult<IReadOnlyList<object>>.Ok(result.Data?.Cast<object>().ToList() ?? [], result.StatusCode)
                : ApiResult<IReadOnlyList<object>>.Fail(result.Error ?? Strings.ErrorRequestFailed, result.StatusCode);
        };

    public string PageTitle { get; }
    public bool UsesFlight { get; }
    public string FlightLabel => Strings.GridFlight;
    public string? QueryPlaceholder { get; }
    public bool HasQuery => QueryPlaceholder is not null;
    public bool HasAction => _action is not null;
    public bool NeedsReason => _action?.NeedsReason == true;
    public string ActionLabel => _action?.Label ?? string.Empty;
    public string ReasonTitle => Strings.GridReason;
    public ICommand RefreshCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ExecuteActionCommand { get; }
    public ICommand BackCommand { get; }

    /// <summary>Set by a list page to react to a tap on a row (a query page with an action selects the row instead).</summary>
    public Func<object, Task>? RowTapped { get; set; }

    /// <summary>Raised when the query box should take the focus (page appears, an action finished).</summary>
    public event Action? QueryFocusRequested;

    private IReadOnlyList<object> _rows = [];
    public IReadOnlyList<object> Rows
    {
        get => _rows;
        private set => SetField(ref _rows, value);
    }

    private IReadOnlyList<FlightChoice> _flights = [];
    public IReadOnlyList<FlightChoice> Flights
    {
        get => _flights;
        private set => SetField(ref _flights, value);
    }

    private FlightChoice? _selectedFlight;
    public FlightChoice? SelectedFlight
    {
        get => _selectedFlight;
        set
        {
            if (!SetField(ref _selectedFlight, value)) return;
            if (HasQuery) ClearResults(value is null ? Strings.GridSelectFlight : string.Empty);
            else _ = LoadRowsAsync();
        }
    }

    private string _fixedFlightText = string.Empty;
    /// <summary>The flight this page was opened for (empty when the user picks one).</summary>
    public string FixedFlightText
    {
        get => _fixedFlightText;
        private set
        {
            if (!SetField(ref _fixedFlightText, value)) return;
            OnPropertyChanged(nameof(HasFixedFlight));
            OnPropertyChanged(nameof(ShowFixedFlightText));
            OnPropertyChanged(nameof(ShowFlightPicker));
        }
    }

    public bool HasFixedFlight => _fixedFlightId > 0;

    private bool _hasFlightCard;
    /// <summary>The flight card shows the flight, so the plain text line is not needed.</summary>
    public bool ShowFixedFlightText => HasFixedFlight && !_hasFlightCard;
    public bool ShowFlightPicker => UsesFlight && !HasFixedFlight;

    private string _queryText = string.Empty;
    public string QueryText
    {
        get => _queryText;
        set => SetField(ref _queryText, value ?? string.Empty);
    }

    private object? _selectedRow;
    public object? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            if (!SetField(ref _selectedRow, value)) return;
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectedText));
        }
    }

    public bool HasSelection => _selectedRow is not null;
    public string SelectedText => _selectedRow is { } row && _action is not null ? _action.Describe(row) : Strings.GridTapRow;

    private IReadOnlyList<ReasonChoice> _reasons = [];
    public IReadOnlyList<ReasonChoice> Reasons
    {
        get => _reasons;
        private set => SetField(ref _reasons, value);
    }

    private ReasonChoice? _selectedReason;
    public ReasonChoice? SelectedReason
    {
        get => _selectedReason;
        set => SetField(ref _selectedReason, value);
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetField(ref _isBusy, value);
    }

    private string? _message;
    public string? Message
    {
        get => _message;
        private set
        {
            if (SetField(ref _message, value)) OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(_message);

    private string? _info;
    /// <summary>Positive feedback, for example "Bag unloaded".</summary>
    public string? Info
    {
        get => _info;
        private set
        {
            if (SetField(ref _info, value)) OnPropertyChanged(nameof(HasInfo));
        }
    }

    public bool HasInfo => !string.IsNullOrEmpty(_info);

    private string _emptyText = string.Empty;
    public string EmptyText
    {
        get => _emptyText;
        private set => SetField(ref _emptyText, value);
    }

    private string _countText = string.Empty;
    public string CountText
    {
        get => _countText;
        private set => SetField(ref _countText, value);
    }

    /// <summary>The page was opened for one flight (from the flight menu): no picker, rows of this flight.</summary>
    public void SetFlight(int flightId, string label, bool hasFlightCard = false)
    {
        _fixedFlightId = flightId;
        _hasFlightCard = hasFlightCard;
        OnPropertyChanged(nameof(ShowFixedFlightText));
        FixedFlightText = label;
    }

    /// <summary>Called when the page appears.</summary>
    public async Task InitializeAsync()
    {
        if (NeedsReason && !_reasonsLoaded) await LoadReasonsAsync();

        if (HasQuery)
        {
            if (ShowFlightPicker && Flights.Count == 0) await LoadFlightsAsync();
            else if (Rows.Count == 0 && !HasMessage) EmptyText = Strings.GridSearchHint;
            QueryFocusRequested?.Invoke();
            return;
        }
        await RefreshAsync();
    }

    public void Cancel() => _cts?.Cancel();

    /// <summary>A row was tapped in the grid.</summary>
    public async Task OnRowTappedAsync(object row)
    {
        if (HasAction)
        {
            Info = null;
            SelectedRow = row;
        }
        else if (RowTapped is { } handler)
        {
            await handler(row);
        }
    }

    private async Task RefreshAsync()
    {
        if (HasQuery)
        {
            if (ShowFlightPicker) await LoadFlightsAsync();
            else if (!string.IsNullOrWhiteSpace(QueryText)) await LoadRowsAsync();
        }
        else if (ShowFlightPicker) await LoadFlightsAsync();
        else await LoadRowsAsync();
    }

    private async Task LoadReasonsAsync()
    {
        var result = await _api.GetPlainAsync<List<SystemConfigurationDto>>("api/system-configs");
        if (!result.Success)
        {
            Message = result.Error ?? Strings.ErrorRequestFailed;
            return;
        }

        Reasons = (result.Data ?? [])
            .Where(c => c.Key.StartsWith(_forceReasonPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Description ?? c.Value)
            .Select(c => new ReasonChoice(c.Value, c.Description ?? c.Value))
            .ToList();
        _reasonsLoaded = true;
        if (Reasons.Count == 0) Message = Strings.GridNoReasons;
    }

    private async Task LoadFlightsAsync()
    {
        var ct = StartOperation();
        try
        {
            var result = await _api.GetPlainAsync<List<DepartureFlightDto>>("api/departure/flights", ct);
            if (ct.IsCancellationRequested) return;
            if (!result.Success)
            {
                Fail(result.Error);
                return;
            }

            var flights = (result.Data ?? [])
                .Select(f => new FlightChoice(f.Id, FlightChoice.Describe(f)))
                .ToList();
            var keep = _selectedFlight is null ? null : flights.FirstOrDefault(f => f.Id == _selectedFlight.Id);

            // Replacing the list makes the Picker clear its selection, so the previous flight is restored afterwards.
            Flights = flights;
            IsBusy = false;
            if (keep is not null)
            {
                _selectedFlight = keep;
                OnPropertyChanged(nameof(SelectedFlight));
                if (!HasQuery) await LoadRowsAsync();
            }
            else
            {
                SelectedFlight = null;
                ClearResults(flights.Count == 0 ? Strings.GridNoRecords : Strings.GridSelectFlight);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task LoadRowsAsync()
    {
        var flightId = _fixedFlightId > 0 ? _fixedFlightId : _selectedFlight?.Id ?? 0;
        if (UsesFlight && flightId == 0)
        {
            ClearResults(Strings.GridSelectFlight);
            return;
        }

        var query = QueryText.Trim();
        if (HasQuery && query.Length == 0)
        {
            ClearResults(Strings.GridSearchHint);
            return;
        }

        var ct = StartOperation();
        try
        {
            var result = await _load(_api, flightId, query, ct);
            if (ct.IsCancellationRequested) return;
            if (!result.Success)
            {
                Fail(result.Error);
                return;
            }

            IsBusy = false;
            var rows = result.Data ?? [];
            Rows = rows;
            CountText = Strings.GridRecordCount(rows.Count);
            EmptyText = rows.Count == 0 ? Strings.GridNoRecords : string.Empty;
            // A single hit needs no tap: the operator scanned one bag, so it is the one to act on.
            SelectedRow = HasAction && rows.Count == 1 ? rows[0] : null;
        }
        catch (OperationCanceledException) { }
    }

    private async Task ExecuteActionAsync()
    {
        if (_action is null || _selectedRow is not { } row) return;
        if (NeedsReason && _selectedReason is null)
        {
            Info = null;
            Message = Strings.GridSelectReason;
            return;
        }

        var ct = StartOperation();
        try
        {
            var flightId = _fixedFlightId > 0 ? _fixedFlightId : _selectedFlight?.Id ?? 0;
            var result = await _action.Execute(_api, row, _selectedReason?.Code, flightId, ct);
            if (ct.IsCancellationRequested) return;
            IsBusy = false;
            if (!result.Success)
            {
                Message = result.Error ?? Strings.ErrorRequestFailed;
                return;
            }

            // Ready for the next bag: clear the box and the results, keep the confirmation visible.
            QueryText = string.Empty;
            OnPropertyChanged(nameof(QueryText));
            SelectedReason = null;
            ClearResults(Strings.GridSearchHint);
            Info = result.Data;
            QueryFocusRequested?.Invoke();
        }
        catch (OperationCanceledException) { }
    }

    private void ClearResults(string emptyText)
    {
        Rows = [];
        SelectedRow = null;
        CountText = string.Empty;
        EmptyText = emptyText;
    }

    private CancellationToken StartOperation()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        Message = null;
        Info = null;
        EmptyText = string.Empty;
        return _cts.Token;
    }

    private void Fail(string? error)
    {
        IsBusy = false;
        Rows = [];
        SelectedRow = null;
        CountText = string.Empty;
        Message = error ?? Strings.ErrorRequestFailed;
    }
}
