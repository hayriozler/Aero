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

        var isDeparture = FlightCardViewModel.IsDeparture(query);
        var suffix = FlightCardViewModel.Suffix(flightId, query);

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

        BindingContext = new FlightMenuViewModel(
            isDeparture ? Strings.MenuDepartureFlights : Strings.MenuArrivalFlights, FlightCardViewModel.FromQuery(query), items);
    }
}

/// <summary>What the flight card at the top of the sub menu and of every page opened from it shows.</summary>
public sealed record FlightCardViewModel(
    string Number, string DateTime, string Route, string StatusText, Color StatusColor, string TimeLabel, string Time)
{
    private static readonly string[] _keys = ["label", "direction", "number", "date", "time", "airport", "status"];

    private static string Text(IDictionary<string, object> query, string key) =>
        query.TryGetValue(key, out var v) ? v?.ToString() ?? string.Empty : string.Empty;

    public static bool IsDeparture(IDictionary<string, object> query) => Text(query, "direction") != "arrival";

    /// <summary>The query string that opens a page of the flight and carries everything the flight card shows.</summary>
    public static string Suffix(int flightId, IDictionary<string, object> query) =>
        $"?flightId={flightId}" + string.Concat(_keys.Select(k => $"&{k}={Uri.EscapeDataString(Text(query, k))}"));

    /// <summary>The card of the flight a page was opened for, or null when the route carries no flight number.</summary>
    public static FlightCardViewModel? FromQuery(IDictionary<string, object> query)
    {
        var number = Text(query, "number");
        if (number.Length == 0)
            return null;

        var isDeparture = IsDeparture(query);
        var date = Text(query, "date");
        var status = Text(query, "status");
        var airport = Text(query, "airport");
        var time = Text(query, "time");
        return new FlightCardViewModel(
            Number: number,
            DateTime: $"{(date.Length == 5 ? $"{date[..2]} {date[2..]}" : date)} • {time}",
            Route: airport,
            StatusText: Strings.FlightStatusText(status),
            StatusColor: StatusColorFor(status),
            TimeLabel: isDeparture ? Strings.FlightDeparture : Strings.FlightArrival,
            Time: time);
    }

    private static Color StatusColorFor(string status) => status switch
    {
        "Delayed" => Color.FromArgb("#FFB300"),
        "Cancelled" or "Diverted" => Color.FromArgb("#E53935"),
        _ => Color.FromArgb("#2ECC71")
    };
}

public sealed class FlightMenuViewModel(string title, FlightCardViewModel? card, IReadOnlyList<MenuItemViewModel> items) : BaseViewModel
{
    public string PageTitle { get; } = title;
    public FlightCardViewModel? Card { get; } = card;
    public IReadOnlyList<MenuItemViewModel> MenuItems { get; } = items;
    public Command BackCommand { get; } = new(async () => await Shell.Current.GoToAsync(".."));
}
