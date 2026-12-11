using System.Windows.Input;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;

namespace Aero.Scanner.Mobile.ViewModels;

/// <summary>A code and the text the operator sees for it. ToString is what the Picker shows.</summary>
public sealed class Choice(string code, string text)
{
    public string Code { get; } = code;
    public string Text { get; } = text;
    public override string ToString() => Text;
}

/// <summary>Adds a vehicle (container) to the departure flight the page was opened for.</summary>
public sealed class AddVehicleViewModel : BaseViewModel
{
    private readonly ApiClient _api;
    private readonly ContainerLookups _lookups;
    private int _flightId;
    private int _containerId;
    private List<ContainerClassDto> _allClasses = [];
    private bool _loaded;

    public AddVehicleViewModel(ApiClient api, ContainerLookups lookups)
    {
        _api = api;
        _lookups = lookups;
        SaveCommand = new Command(async () => await SaveAsync());
        BackCommand = new Command(async () => await Shell.Current.GoToAsync(".."));
    }

    /// <summary>True when an existing vehicle is being changed instead of a new one added.</summary>
    public bool IsEdit => _containerId > 0;
    public string PageTitle => IsEdit ? Strings.MenuUpdateVehicle : Strings.MenuAddVehicle;
    public string CodeLabel => Strings.AddVehicleCode;
    public string TypeLabel => Strings.AddVehicleType;
    public string ClassLabel => Strings.AddVehicleClass;
    public string StatusLabel => Strings.AddVehicleStatus;
    public string DestinationLabel => Strings.AddVehicleDestination;
    public string SaveLabel => Strings.AddVehicleSave;
    public ICommand SaveCommand { get; }
    public ICommand BackCommand { get; }

    private string _flightText = string.Empty;
    public string FlightText
    {
        get => _flightText;
        private set => SetField(ref _flightText, value);
    }

    private string _containerCode = string.Empty;
    public string ContainerCode
    {
        get => _containerCode;
        set => SetField(ref _containerCode, value ?? string.Empty);
    }

    private IReadOnlyList<Choice> _destinations = [];
    /// <summary>The destinations of the flight: the next airport and the final one when they differ.</summary>
    public IReadOnlyList<Choice> Destinations
    {
        get => _destinations;
        private set => SetField(ref _destinations, value);
    }

    private Choice? _selectedDestination;
    public Choice? SelectedDestination
    {
        get => _selectedDestination;
        set => SetField(ref _selectedDestination, value);
    }

    private IReadOnlyList<Choice> _types = [];
    public IReadOnlyList<Choice> Types
    {
        get => _types;
        private set => SetField(ref _types, value);
    }

    private IReadOnlyList<Choice> _classes = [];
    public IReadOnlyList<Choice> Classes
    {
        get => _classes;
        private set => SetField(ref _classes, value);
    }

    private IReadOnlyList<Choice> _statuses = [];
    public IReadOnlyList<Choice> Statuses
    {
        get => _statuses;
        private set => SetField(ref _statuses, value);
    }

    private Choice? _selectedType;
    public Choice? SelectedType
    {
        get => _selectedType;
        set
        {
            if (!SetField(ref _selectedType, value)) return;
            // A container class belongs to a container type.
            Classes = _allClasses
                .Where(c => value is not null && c.ContainerTypeCode == value.Code)
                .Select(c => new Choice(c.ClassCode, c.Description ?? c.ClassCode))
                .ToList();
            SelectedClass = null;
        }
    }

    private Choice? _selectedClass;
    public Choice? SelectedClass
    {
        get => _selectedClass;
        set => SetField(ref _selectedClass, value);
    }

    private Choice? _selectedStatus;
    public Choice? SelectedStatus
    {
        get => _selectedStatus;
        set => SetField(ref _selectedStatus, value);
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
    public string? Info
    {
        get => _info;
        private set
        {
            if (SetField(ref _info, value)) OnPropertyChanged(nameof(HasInfo));
        }
    }

    public bool HasInfo => !string.IsNullOrEmpty(_info);

    /// <param name="airport">The flight's destination text: one airport, or "NEXT/FINAL" for a flight with a stop.</param>
    public void SetFlight(int flightId, string label, string airport)
    {
        _flightId = flightId;
        FlightText = label;
        Destinations = airport
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(a => a.ToUpperInvariant())
            .Distinct()
            .Select(a => new Choice(a, a))
            .ToList();
        SelectAloneDestination();
    }

    // Replacing the list makes the Picker clear its selection, so a single destination is selected afterwards.
    private void SelectAloneDestination() =>
        SelectedDestination = Destinations.Count == 1 ? Destinations[0] : null;

    /// <summary>Switches the page to changing vehicle <paramref name="containerId"/>; the fields fill in once it is loaded.</summary>
    public void SetContainer(int containerId)
    {
        _containerId = containerId;
        _loaded = false;
        OnPropertyChanged(nameof(IsEdit));
        OnPropertyChanged(nameof(PageTitle));
    }

    /// <summary>Loads the types, classes and statuses once, when the page first appears.</summary>
    public async Task InitializeAsync()
    {
        if (SelectedDestination is null && Destinations.Count == 1) SelectAloneDestination();
        if (_loaded) return;
        IsBusy = true;
        Message = null;
        try
        {
            var error = await _lookups.EnsureLoadedAsync();
            if (error is not null)
            {
                Message = error;
                return;
            }

            _allClasses = _lookups.Classes.ToList();
            Types = _lookups.Types.Select(t => new Choice(t.Code, t.Description)).ToList();
            Statuses = _lookups.Statuses.Select(x => new Choice(x.Code, x.Text)).ToList();

            if (IsEdit)
            {
                var current = await _api.GetPlainAsync<ContainerDto>($"api/containers/{_containerId}");
                if (!current.Success || current.Data is null)
                {
                    Message = current.Error ?? Strings.ErrorRequestFailed;
                    return;
                }

                var c = current.Data;
                _flightId = c.FlightId;
                ContainerCode = c.ContainerCode;
                var destination = (c.ContainerDestination ?? string.Empty).Trim().ToUpperInvariant();
                Destinations = destination.Length == 0 ? [] : [new Choice(destination, destination)];
                SelectAloneDestination();
                SelectedType = Types.FirstOrDefault(t => t.Code == c.ContainerTypeCode);
                SelectedClass = Classes.FirstOrDefault(x => x.Code == c.ContainerClassCode);
                SelectedStatus = Statuses.FirstOrDefault(x => x.Code == c.ContainerStatusCode);
            }

            _loaded = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SaveAsync()
    {
        Info = null;
        Message = null;

        var code = ContainerCode.Trim();
        if (code.Length == 0 || _selectedDestination is null || _selectedType is null || _selectedClass is null || _selectedStatus is null)
        {
            Message = Strings.AddVehicleRequired;
            return;
        }

        IsBusy = true;
        try
        {
            var result = IsEdit
                ? await _api.PutPlainAsync<ContainerDto>(
                    $"api/containers/{_containerId}",
                    new UpdateContainerRequest(code, _selectedType.Code, _selectedStatus.Code, _selectedClass.Code, _selectedDestination.Code))
                : await _api.PostPlainAsync<ContainerDto>(
                    "api/containers",
                    new CreateContainerRequest(_flightId, code, _selectedType.Code, _selectedStatus.Code, _selectedClass.Code, _selectedDestination.Code));
            if (!result.Success)
            {
                Message = result.Error ?? Strings.ErrorRequestFailed;
                return;
            }

            if (IsEdit)
            {
                Info = Strings.VehicleUpdated(code.ToUpperInvariant());
                return;
            }

            // Ready for the next vehicle: type, class and status usually stay the same, the code does not.
            ContainerCode = string.Empty;
            Info = Strings.VehicleAdded(code.ToUpperInvariant());
        }
        finally
        {
            IsBusy = false;
        }
    }
}
