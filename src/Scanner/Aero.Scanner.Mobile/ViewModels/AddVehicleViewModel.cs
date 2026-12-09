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
    private const string _statusPrefix = "CONTAINER_STATUS.";

    private readonly ApiClient _api;
    private int _flightId;
    private List<ContainerClassDto> _allClasses = [];
    private bool _loaded;

    public AddVehicleViewModel(ApiClient api)
    {
        _api = api;
        SaveCommand = new Command(async () => await SaveAsync());
        BackCommand = new Command(async () => await Shell.Current.GoToAsync(".."));
    }

    public string PageTitle => Strings.MenuAddVehicle;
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

    private string _destination = string.Empty;
    public string Destination
    {
        get => _destination;
        set => SetField(ref _destination, value ?? string.Empty);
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

    public void SetFlight(int flightId, string label)
    {
        _flightId = flightId;
        FlightText = label;
    }

    /// <summary>Loads the types, classes and statuses once, when the page first appears.</summary>
    public async Task InitializeAsync()
    {
        if (_loaded) return;
        IsBusy = true;
        Message = null;
        try
        {
            var types = await _api.GetPlainAsync<List<ContainerTypeDto>>("api/container-types");
            var classes = await _api.GetPlainAsync<List<ContainerClassDto>>("api/container-classes");
            var configs = await _api.GetPlainAsync<List<SystemConfigurationDto>>("api/system-configs");

            var error = !types.Success ? types.Error : !classes.Success ? classes.Error : !configs.Success ? configs.Error : null;
            if (error is not null)
            {
                Message = error;
                return;
            }

            _allClasses = classes.Data ?? [];
            Types = (types.Data ?? []).Select(t => new Choice(t.Code, t.Description)).ToList();
            Statuses = (configs.Data ?? [])
                .Where(c => c.Key.StartsWith(_statusPrefix, StringComparison.OrdinalIgnoreCase))
                .Select(c => new Choice(c.Value, c.Description ?? c.Value))
                .ToList();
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
        var destination = Destination.Trim();
        if (code.Length == 0 || destination.Length == 0 || _selectedType is null || _selectedClass is null || _selectedStatus is null)
        {
            Message = Strings.AddVehicleRequired;
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _api.PostPlainAsync<ContainerDto>(
                "api/containers",
                new CreateContainerRequest(_flightId, code, _selectedType.Code, _selectedStatus.Code, _selectedClass.Code, destination));
            if (!result.Success)
            {
                Message = result.Error ?? Strings.ErrorRequestFailed;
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
