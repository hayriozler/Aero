using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Baggage load of the departure flight picked in the flight menu: type or scan the bag tag, check the bag, press LOAD.
public partial class LoadBaggagePage : GridPage
{
    public LoadBaggagePage(ApiClient api, AppConfig config) : base(
        GridViewModel.Query(Strings.MenuLoadBaggage, api, Strings.QueryBagTagHint, flightScoped: true, BagQuery.SearchAsync,
            new GridAction(Strings.ActionLoad, BagQuery.Describe, NeedsReason: false,
                (a, row, _, flightId, ct) => BagQuery.LoadAsync(a, config, row, flightId, ct))),
        BagQuery.Columns())
        => InitializeComponent();
}
