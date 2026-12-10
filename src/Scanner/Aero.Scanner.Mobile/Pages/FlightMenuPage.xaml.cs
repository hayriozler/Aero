using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

/// <summary>
/// The sub menu of one flight. A departure flight offers its vehicles, adding a vehicle, baggage load, baggage unload and
/// force load; an arrival flight offers baggage unload. Every entry opens its page with the same <c>flightId</c> and <c>label</c>.
/// </summary>
public partial class FlightMenuPage : ContentPage, IQueryAttributable, IKeyNavigable
{
    private static readonly Color[] _palette =
    [
        Color.FromArgb("#2E7D32"),
        Color.FromArgb("#E65100"),
        Color.FromArgb("#6A1B9A"),
        Color.FromArgb("#00695C"),
        Color.FromArgb("#AD1457")
    ];

    public FlightMenuPage() => InitializeComponent();

    public bool HandleKey(MenuKey key) => MenuKeyboard.Handle(MenuList, key);

    protected override void OnAppearing()
    {
        base.OnAppearing();
        MenuKeyboard.SelectFirst(MenuList);
    }

    /// <summary>The route that opens the sub menu of a departure flight.</summary>
    public static string RouteFor(DepartureFlightDto f) => Route(
        f.Id, FlightChoice.Describe(f), isDeparture: true, $"{f.AirlineCode}{f.FlightNumber}", f.FlightIataDate,
        f.OperationDateTime, f.Destination, f.Status.ToString());

    /// <summary>The route that opens the sub menu of an arrival flight.</summary>
    public static string RouteFor(ArrivalFlightDto f) => Route(
        f.Id, $"{f.AirlineCode}{f.FlightNumber}  {f.FlightIataDate}  {f.Destination}  {f.OperationDateTime.ToLocalTime():HH:mm}",
        isDeparture: false, $"{f.AirlineCode}{f.FlightNumber}", f.FlightIataDate, f.OperationDateTime, f.Destination, f.Status.ToString());

    private static string Route(int id, string label, bool isDeparture, string number, string date, DateTime time, string airport, string status) =>
        $"{nameof(FlightMenuPage)}?flightId={id}&label={Uri.EscapeDataString(label)}&direction={(isDeparture ? "departure" : "arrival")}" +
        $"&number={Uri.EscapeDataString(number)}&date={Uri.EscapeDataString(date)}&time={time.ToLocalTime():HH:mm}" +
        $"&airport={Uri.EscapeDataString(airport)}&status={Uri.EscapeDataString(status)}";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("flightId", out var id) || !int.TryParse(id?.ToString(), out var flightId))
            return;

        string Text(string key) => query.TryGetValue(key, out var v) ? v?.ToString() ?? string.Empty : string.Empty;

        var label = Text("label");
        var isDeparture = Text("direction") != "arrival";
        var suffix = $"?flightId={flightId}&label={Uri.EscapeDataString(label)}";

        (string Title, string Route, string Icon)[] entries = isDeparture
            ?
            [
                (Strings.MenuVehicleList, nameof(VehicleListPage), "park_position.png"),
                (Strings.MenuAddVehicle, nameof(AddVehiclePage), "park_position.png"),
                (Strings.MenuLoadBaggage, nameof(LoadBaggagePage), "departurebelt.png"),
                (Strings.MenuBaggageUnload, nameof(BaggageToUnloadPage), "arrivalbelt.png"),
                (Strings.MenuForceLoad, nameof(ForceLoadPage), "baggage.png")
            ]
            :
            [
                (Strings.MenuBaggageUnload, nameof(ArrivalBaggageUnloadPage), "arrivalbelt.png")
            ];

        var items = new List<MenuItemViewModel>(entries.Length);
        for (var i = 0; i < entries.Length; i++)
        {
            items.Add(new MenuItemViewModel
            {
                Title = entries[i].Title,
                Route = entries[i].Route,
                Icon = entries[i].Icon,
                Background = _palette[i % _palette.Length],
                NavigateCommand = new Command<string>(async r => await Shell.Current.GoToAsync(r + suffix))
            });
        }

        var date = Text("date");
        var status = Text("status");
        var card = new FlightCardViewModel(
            Number: Text("number"),
            DateTime: $"{(date.Length == 5 ? $"{date[..2]} {date[2..]}" : date)} • {Text("time")}",
            Route: isDeparture ? $"→ {Text("airport")}" : $"{Text("airport")} →",
            StatusText: Strings.FlightStatusText(status),
            StatusColor: StatusColor(status),
            TimeLabel: isDeparture ? Strings.FlightDeparture : Strings.FlightArrival,
            Time: Text("time"));

        BindingContext = new FlightMenuViewModel(
            isDeparture ? Strings.MenuDepartureFlights : Strings.MenuArrivalFlights, card, items);
    }

    private static Color StatusColor(string status) => status switch
    {
        "Delayed" => Color.FromArgb("#FFB300"),
        "Cancelled" or "Diverted" => Color.FromArgb("#E53935"),
        _ => Color.FromArgb("#2ECC71")
    };
}

/// <summary>What the flight card at the top of the sub menu shows.</summary>
public sealed record FlightCardViewModel(
    string Number, string DateTime, string Route, string StatusText, Color StatusColor, string TimeLabel, string Time);

public sealed class FlightMenuViewModel(string title, FlightCardViewModel card, IReadOnlyList<MenuItemViewModel> items) : BaseViewModel
{
    public string PageTitle { get; } = title;
    public FlightCardViewModel Card { get; } = card;
    public IReadOnlyList<MenuItemViewModel> MenuItems { get; } = items;
    public Command BackCommand { get; } = new(async () => await Shell.Current.GoToAsync(".."));
}
