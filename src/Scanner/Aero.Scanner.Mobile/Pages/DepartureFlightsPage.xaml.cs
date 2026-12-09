using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

public partial class DepartureFlightsPage : GridPage
{
    public DepartureFlightsPage(ApiClient api) : base(
        GridViewModel.For(Strings.MenuDepartureFlights, api, needsFlight: false,
            (a, _, ct) => a.GetPlainAsync<List<DepartureFlightDto>>("api/departure/flights", ct)),
        Columns())
    {
        InitializeComponent();
        // A tap on a flight opens its sub menu (vehicles, add vehicle, baggage unload, force load).
        ViewModel.RowTapped = OpenFlightMenuAsync;
    }

    private static Task OpenFlightMenuAsync(object row) =>
        row is DepartureFlightDto f
            ? Shell.Current.GoToAsync($"{nameof(FlightMenuPage)}?flightId={f.Id}&label={Uri.EscapeDataString(FlightChoice.Describe(f))}")
            : Task.CompletedTask;

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<DepartureFlightDto>(Strings.ColFlight, 90, f => $"{f.AirlineCode}{f.FlightNumber}"),
        GridColumn.Create<DepartureFlightDto>(Strings.ColDate, 80, f => f.FlightIataDate),
        GridColumn.Create<DepartureFlightDto>(Strings.ColTime, 70, f => f.OperationDateTime.ToLocalTime(), "HH:mm"),
        GridColumn.Create<DepartureFlightDto>(Strings.ColDestination, 90, f => f.Destination),
        GridColumn.Create<DepartureFlightDto>(Strings.ColParking, 90, f => f.ParkingPosition),
        GridColumn.Create<DepartureFlightDto>(Strings.ColRegistration, 90, f => f.Registration),
        GridColumn.Create<DepartureFlightDto>(Strings.ColStatus, 110, f => f.Status),
        GridColumn.Create<DepartureFlightDto>(Strings.ColTerminal, 60, f => f.Terminal),
        GridColumn.Create<DepartureFlightDto>(Strings.ColGate, 70, f => f.Gate),
        GridColumn.Create<DepartureFlightDto>(Strings.ColCheckIn, 90, f => f.CheckIn),
        GridColumn.Create<DepartureFlightDto>(Strings.ColChute, 70, f => f.Chute),
        GridColumn.Number<DepartureFlightDto>(Strings.ColExpected, f => f.ExpectedBagCount),
        GridColumn.Number<DepartureFlightDto>(Strings.ColLoaded, f => f.LoadedBagCount, 64),
        GridColumn.Number<DepartureFlightDto>(Strings.ColWaiting, f => f.WaitingToLoadBagCount),
        GridColumn.Number<DepartureFlightDto>(Strings.ColMissing, f => f.MissingBagCount),
        GridColumn.Number<DepartureFlightDto>(Strings.ColReconciled, f => f.ReconciledBagCount, 64),
        GridColumn.Number<DepartureFlightDto>(Strings.ColRush, f => f.RushBagCount),
        GridColumn.Number<DepartureFlightDto>(Strings.ColPriority, f => f.PriorityBagCount),
        GridColumn.Create<DepartureFlightDto>(Strings.ColCompany, 130, f => f.HandlingCompanyName ?? f.HandlingCompanyCode)
    ];
}
