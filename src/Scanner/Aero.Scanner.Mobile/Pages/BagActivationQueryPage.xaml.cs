using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Bag tag query: type or scan a tag, the result grid lists every bag with that tag (passenger, flight, status).
// A handling agent only gets bags of its own flights; an airport operator gets all of them (enforced by the API).
public partial class BagActivationQueryPage : GridPage
{
    public BagActivationQueryPage(ApiClient api) : base(
        GridViewModel.Query(Strings.MenuBagActivation, api, Strings.QueryBagTagHint, flightScoped: false, BagQuery.SearchAsync),
        BagQuery.Columns())
        => InitializeComponent();
}
