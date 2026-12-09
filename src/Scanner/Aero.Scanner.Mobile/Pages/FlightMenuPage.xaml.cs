using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

/// <summary>
/// The sub menu of one departure flight: its vehicles, adding a vehicle, baggage unload and force load.
/// Every entry opens its page with the same <c>flightId</c> and <c>label</c>.
/// </summary>
public partial class FlightMenuPage : ContentPage, IQueryAttributable, IKeyNavigable
{
    private static readonly Color[] _palette =
    [
        Color.FromArgb("#2E7D32"),
        Color.FromArgb("#E65100"),
        Color.FromArgb("#6A1B9A"),
        Color.FromArgb("#00695C")
    ];

    public FlightMenuPage() => InitializeComponent();

    public bool HandleKey(MenuKey key) => MenuKeyboard.Handle(MenuList, key);

    protected override void OnAppearing()
    {
        base.OnAppearing();
        MenuKeyboard.SelectFirst(MenuList);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("flightId", out var id) || !int.TryParse(id?.ToString(), out var flightId))
            return;

        var label = query.TryGetValue("label", out var text) ? text?.ToString() ?? string.Empty : string.Empty;
        var suffix = $"?flightId={flightId}&label={Uri.EscapeDataString(label)}";

        (string Title, string Route)[] entries =
        [
            (Strings.MenuVehicleList, nameof(VehicleListPage)),
            (Strings.MenuAddVehicle, nameof(AddVehiclePage)),
            (Strings.MenuBaggageUnload, nameof(BaggageToUnloadPage)),
            (Strings.MenuForceLoad, nameof(ForceLoadPage))
        ];

        var items = new List<MenuItemViewModel>(entries.Length);
        for (var i = 0; i < entries.Length; i++)
        {
            var route = entries[i].Route;
            items.Add(new MenuItemViewModel
            {
                Title = entries[i].Title,
                Route = route,
                Background = _palette[i % _palette.Length],
                NavigateCommand = new Command<string>(async r => await Shell.Current.GoToAsync(r + suffix))
            });
        }

        BindingContext = new FlightMenuViewModel(Strings.MenuDepartureFlights, label, items);
    }
}

public sealed class FlightMenuViewModel(string title, string flightText, IReadOnlyList<MenuItemViewModel> items) : BaseViewModel
{
    public string PageTitle { get; } = title;
    public string FlightText { get; } = flightText;
    public IReadOnlyList<MenuItemViewModel> MenuItems { get; } = items;
    public Command BackCommand { get; } = new(async () => await Shell.Current.GoToAsync(".."));
}
