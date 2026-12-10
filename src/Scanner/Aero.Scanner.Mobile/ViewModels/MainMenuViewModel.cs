using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Pages;

namespace Aero.Scanner.Mobile.ViewModels;

public sealed class MainMenuViewModel : BaseViewModel
{
    private static readonly Color[] _palette =
    [
        Color.FromArgb("#1565C0"), // blue
        Color.FromArgb("#2E7D32"), // green
        Color.FromArgb("#E65100"), // orange
        Color.FromArgb("#6A1B9A"), // purple
        Color.FromArgb("#00695C"), // teal
    ];

    private IReadOnlyList<MenuItemViewModel> _menuItems;
    public IReadOnlyList<MenuItemViewModel> MenuItems
    {
        get => _menuItems;
        private set => SetField(ref _menuItems, value);
    }

    public MainMenuViewModel()
    {
        _menuItems = BuildMenuItems();
        Strings.LanguageChanged += () => MenuItems = BuildMenuItems();
    }

    private static List<MenuItemViewModel> BuildMenuItems()
    {
        var definitions = new[]
        {
            (Strings.MenuArrivalFlights,    nameof(ArrivalFlightsPage),     "arrivalbelt.png"),
            (Strings.MenuDepartureFlights,  nameof(DepartureFlightsPage),   "departurebelt.png"),
            (Strings.MenuStatus,            nameof(StatusPage),             "aircraft.png"),
            (Strings.MenuBagActivation,     nameof(BagActivationQueryPage), "baggage.png"),
            (Strings.MenuDownloadBaggage,   nameof(DownloadBaggagePage),    "baggage.png"),
            (Strings.MenuDepartureStatus,   nameof(DepartureStatusPage),    "gate.png"),
            (Strings.MenuPassengerQuery,    nameof(PassengerQueryPage),     "passenger.png"),
            (Strings.MenuDeviceQuery,       nameof(DeviceQueryPage),        "counter.png"),
            (Strings.MenuConnectionBaggage, nameof(ConnectionBaggagePage),  "baggage.png"),
        };

        var items = new List<MenuItemViewModel>(definitions.Length);
        for (var i = 0; i < definitions.Length; i++)
        {
            var (title, route, icon) = definitions[i];
            items.Add(new MenuItemViewModel
            {
                Title = title,
                Route = route,
                Icon = icon,
                Background = _palette[i % _palette.Length],
                NavigateCommand = new Command<string>(static async r =>
                    await Shell.Current.GoToAsync(r))
            });
        }
        return items;
    }
}
