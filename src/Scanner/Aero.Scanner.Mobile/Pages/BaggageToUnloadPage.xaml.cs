using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Baggage unload of the flight picked in the flight menu: type or scan the bag tag, check the bag, press UNLOAD.
public partial class BaggageToUnloadPage : GridPage
{
    public BaggageToUnloadPage(ApiClient api, AppConfig config, PendingScans scans) : base(
        GridViewModel.Query(Strings.MenuBaggageUnload, api, Strings.QueryBagTagHint, flightScoped: true, BagQuery.SearchAsync,
            new GridAction(Strings.ActionUnload, BagQuery.Describe, NeedsReason: false,
                (a, row, _, flightId, ct) => BagQuery.UnloadAsync(a, config, scans, row, flightId, ct))),
        BagQuery.Columns())
        => InitializeComponent();
}
