using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Force (hard) load of the flight picked in the flight menu: same as unload, plus a reason from the predefined list
// (system configuration FORCE_REASON.*).
public partial class ForceLoadPage : GridPage
{
    public ForceLoadPage(ApiClient api, AppConfig config, PendingScans scans) : base(
        GridViewModel.Query(Strings.MenuForceLoad, api, Strings.QueryBagTagHint, flightScoped: true, BagQuery.SearchAsync,
            new GridAction(Strings.ActionForceLoad, BagQuery.Describe, NeedsReason: true,
                (a, row, reason, flightId, ct) => BagQuery.ForceLoadAsync(a, config, scans, row, reason, flightId, ct))),
        BagQuery.Columns())
        => InitializeComponent();
}
