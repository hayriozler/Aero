using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

public partial class ArrivalFlightsPage : GridPage
{
    public ArrivalFlightsPage(ApiClient api) : base(
        GridViewModel.For(Strings.MenuArrivalFlights, api, needsFlight: false,
            (a, _, ct) => a.GetPlainAsync<List<ArrivalFlightDto>>("api/arrival/flights", ct)),
        Columns())
    {
        InitializeComponent();
        // A tap on a flight opens its sub menu (baggage unload).
        ViewModel.RowTapped = OpenFlightMenuAsync;
    }

    private static Task OpenFlightMenuAsync(object row) =>
        row is ArrivalFlightDto f
            ? Shell.Current.GoToAsync(FlightMenuPage.RouteFor(f))
            : Task.CompletedTask;

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<ArrivalFlightDto>(Strings.ColFlight, 90, f => $"{f.AirlineCode}{f.FlightNumber}"),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColDate, 80, f => f.FlightIataDate),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColTime, 70, f => f.OperationDateTime.ToLocalTime(), "HH:mm"),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColOrigin, 90, f => f.Destination),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColParking, 90, f => f.ParkingPosition),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColRegistration, 90, f => f.Registration),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColStatus, 100, f => f.Status),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColTerminal, 60, f => f.Terminal),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColBelt, 60, f => f.Carousel),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColExpected, f => f.ExpectedBagCount),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColUnloaded, f => f.UnloadedBagCount),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColOnAircraft, f => f.RemainingOnAircraftBagCount, 64),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColToBelt, f => f.ToBeltBagCount, 64),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColDelivered, f => f.DeliveredBagCount, 64),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColTransfer, f => f.TransferBagCount),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColMissing, f => f.MissingBagCount),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColUnknown, f => f.UnknownBagCount),
        GridColumn.Number<ArrivalFlightDto>(Strings.ColRush, f => f.RushBagCount),
        GridColumn.Create<ArrivalFlightDto>(Strings.ColCompany, 130, f => f.HandlingCompanyName ?? f.HandlingCompanyCode)
    ];
}
