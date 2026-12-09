using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Passenger query: type a name, the grid lists matching passengers with their flight and number of bags.
// A handling agent only gets passengers of its own flights; an airport operator gets all of them (enforced by the API).
public partial class PassengerQueryPage : GridPage
{
    public PassengerQueryPage(ApiClient api) : base(
        GridViewModel.Query(Strings.MenuPassengerQuery, api, Strings.QueryPassengerHint, flightScoped: false,
            (a, _, name, ct) => a.GetPlainAsync<List<PassengerSearchResultDto>>(
                $"api/departure/passengers/search?name={Uri.EscapeDataString(name)}", ct)),
        Columns())
        => InitializeComponent();

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<PassengerSearchResultDto>(Strings.ColPassenger, 180, p => p.PassengerName),
        GridColumn.Create<PassengerSearchResultDto>(Strings.ColFlight, 90, p => $"{p.AirlineCode}{p.FlightNumber}"),
        GridColumn.Create<PassengerSearchResultDto>(Strings.ColDate, 80, p => p.FlightIataDate),
        GridColumn.Create<PassengerSearchResultDto>(Strings.ColDestination, 70, p => p.Destination),
        GridColumn.Create<PassengerSearchResultDto>(Strings.ColSeq, 60, p => p.SequenceNumber),
        GridColumn.Create<PassengerSearchResultDto>(Strings.ColStatus, 100, p => p.PassengerStatus),
        GridColumn.Number<PassengerSearchResultDto>(Strings.ColBags, p => p.BagCount)
    ];
}
