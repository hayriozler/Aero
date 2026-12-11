using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Vehicles are the containers (ULD / cart / trolley) of one departure flight.
public partial class VehicleListPage : GridPage
{
    public VehicleListPage(ApiClient api) : base(
        GridViewModel.For(Strings.MenuVehicleList, api, needsFlight: true,
            (a, flightId, ct) => a.GetPlainAsync<List<ContainerDto>>($"api/containers?flightId={flightId}", ct)),
        Columns())
    {
        InitializeComponent();
        // A tap on a vehicle opens it for changing.
        ViewModel.RowTapped = row => row is ContainerDto c
            ? Shell.Current.GoToAsync($"{nameof(AddVehiclePage)}{_suffix}&containerId={c.Id}")
            : Task.CompletedTask;
    }

    private string _suffix = string.Empty;

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);
        if (query.TryGetValue("flightId", out var id) && int.TryParse(id?.ToString(), out var flightId))
            _suffix = FlightCardViewModel.Suffix(flightId, query);
    }

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<ContainerDto>(Strings.ColCode, 130, c => c.ContainerCode),
        GridColumn.Create<ContainerDto>(Strings.ColType, 90, c => c.ContainerTypeCode),
        GridColumn.Create<ContainerDto>(Strings.ColStatus, 100, c => c.ContainerStatusCode),
        GridColumn.Create<ContainerDto>(Strings.ColClass, 80, c => c.ContainerClassCode),
        GridColumn.Create<ContainerDto>(Strings.ColDestination, 100, c => c.ContainerDestination)
    ];
}
