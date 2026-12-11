using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Adds a vehicle (container) to the flight picked in the flight menu.
public partial class AddVehiclePage : ContentPage, IQueryAttributable
{
    private readonly AddVehicleViewModel _vm;

    public AddVehiclePage(ApiClient api, ContainerLookups lookups)
    {
        InitializeComponent();
        _vm = new AddVehicleViewModel(api, lookups);
        BindingContext = _vm;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("containerId", out var cid) && int.TryParse(cid?.ToString(), out var containerId))
            _vm.SetContainer(containerId);

        if (query.TryGetValue("flightId", out var id) && int.TryParse(id?.ToString(), out var flightId))
        {
            var card = FlightCardViewModel.FromQuery(query);
            FlightCard.Card = card;
            FlightCard.IsVisible = card is not null;
            FlightTextLabel.IsVisible = card is null;
            _vm.SetFlight(
                flightId,
                query.TryGetValue("label", out var text) ? text?.ToString() ?? string.Empty : string.Empty,
                query.TryGetValue("airport", out var airport) ? airport?.ToString() ?? string.Empty : string.Empty);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.InitializeAsync();
    }
}
