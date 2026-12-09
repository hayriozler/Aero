using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Bag counts of the picked departure flight, one line per counter.
public partial class DepartureStatusPage : GridPage
{
    public sealed record StatusRow(string Item, int Count);

    public DepartureStatusPage(ApiClient api) : base(
        GridViewModel.For(Strings.MenuDepartureStatus, api, needsFlight: true, LoadStatusAsync),
        Columns())
        => InitializeComponent();

    private static async Task<ApiResult<List<StatusRow>>> LoadStatusAsync(ApiClient api, int flightId, CancellationToken ct)
    {
        var result = await api.GetPlainAsync<DepartureFlightDto>($"api/departure/flights/{flightId}", ct);
        if (!result.Success || result.Data is not { } f)
            return ApiResult<List<StatusRow>>.Fail(result.Error ?? Strings.ErrorRequestFailed, result.StatusCode);

        return ApiResult<List<StatusRow>>.Ok(
        [
            new(Strings.ColExpected, f.ExpectedBagCount),
            new(Strings.ColLoaded, f.LoadedBagCount),
            new(Strings.ColWaiting, f.WaitingToLoadBagCount),
            new(Strings.StatOffloaded, f.OffloadedCount),
            new(Strings.StatToOffload, f.ToBeOffloadedCount),
            new(Strings.ColMissing, f.MissingBagCount),
            new(Strings.ColReconciled, f.ReconciledBagCount),
            new(Strings.StatForceLoaded, f.ForceLoadedBagCount),
            new(Strings.StatOnward, f.OnwardBagCount),
            new(Strings.StatTransferLoaded, f.TransferLoadedBagCount),
            new(Strings.StatTransferMissing, f.TransferMissingBagCount),
            new(Strings.StatNotBoarded, f.NotBoardedPassengerBagCount),
            new(Strings.ColRush, f.RushBagCount),
            new(Strings.ColPriority, f.PriorityBagCount)
        ], result.StatusCode);
    }

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<StatusRow>(Strings.ColMetric, 260, r => r.Item),
        GridColumn.Number<StatusRow>(Strings.ColCount, r => r.Count, 90)
    ];
}
