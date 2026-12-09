using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Lists the bags of the picked departure flight. Deleted bags are hidden.
public partial class DownloadBaggagePage : GridPage
{
    public DownloadBaggagePage(ApiClient api) : base(
        GridViewModel.For(Strings.MenuDownloadBaggage, api, needsFlight: true, LoadBagsAsync),
        Columns())
        => InitializeComponent();

    private static async Task<ApiResult<List<DepartureBagDto>>> LoadBagsAsync(ApiClient api, int flightId, CancellationToken ct)
    {
        var result = await api.GetPlainAsync<List<DepartureBagDto>>($"api/departure/bags?flightId={flightId}", ct);
        return result.Success
            ? ApiResult<List<DepartureBagDto>>.Ok((result.Data ?? []).Where(b => !b.IsDeleted).ToList(), result.StatusCode)
            : result;
    }

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<DepartureBagDto>(Strings.ColTag, 140, b => b.TagNumber),
        GridColumn.Create<DepartureBagDto>(Strings.ColPassenger, 170, b => b.PassengerName),
        GridColumn.Create<DepartureBagDto>(Strings.ColDestination, 70, b => b.Destination),
        GridColumn.Create<DepartureBagDto>(Strings.ColSeq, 60, b => b.SequenceNumber),
        GridColumn.Create<DepartureBagDto>(Strings.ColStatus, 110, b => b.DepartureBaggageStatus),
        GridColumn.Create<DepartureBagDto>(Strings.ColWeight, 60, b => b.WeightKg, null, TextAlignment.End),
        GridColumn.Create<DepartureBagDto>(Strings.ColClass, 90, b => b.Class)
    ];
}
