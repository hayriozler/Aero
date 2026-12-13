using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Enums;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

// Baggage unload of the arrival flight picked in the flight menu: type or scan the bag tag, check the bag, press UNLOAD.
public partial class ArrivalBaggageUnloadPage : GridPage
{
    public ArrivalBaggageUnloadPage(ApiClient api, AppConfig config, PendingScans scans) : base(
        GridViewModel.Query(Strings.MenuBaggageUnload, api, Strings.QueryBagTagHint, flightScoped: true, SearchAsync,
            new GridAction(Strings.ActionUnload, Describe, NeedsReason: false,
                (a, row, _, flightId, ct) => UnloadAsync(a, config, scans, row, flightId, ct))),
        Columns())
        => InitializeComponent();

    private static Task<ApiResult<List<ArrivalBagSearchResultDto>>> SearchAsync(ApiClient api, int flightId, string tag, CancellationToken ct)
    {
        var path = $"api/arrival/bags/search?tagNumber={Uri.EscapeDataString(tag)}";
        if (flightId > 0) path += $"&flightId={flightId}";
        return api.GetPlainAsync<List<ArrivalBagSearchResultDto>>(path, ct);
    }

    private static string Describe(object row) =>
        row is ArrivalBagSearchResultDto b ? $"{b.TagNumber} · {b.PassengerName} · {b.AirlineCode}{b.FlightNumber} · {b.Status}" : string.Empty;

    private static async Task<ApiResult<string>> UnloadAsync(ApiClient api, AppConfig config, PendingScans scans, object row, int flightId,
        CancellationToken ct)
    {
        var bag = (ArrivalBagSearchResultDto)row;
        var key = $"arrival:{bag.BagId}";
        var result = await api.PostPlainAsync<ArrivalBagSearchResultDto>(
            $"api/arrival/bags/{bag.BagId}/unload",
            new UnloadBagRequest(config.HhtName.Trim(), flightId, scans.IdFor(key, $"unload:{flightId}")), ct);
        if (!result.Success)
            return ApiResult<string>.Fail(result.Error ?? Strings.ErrorRequestFailed, result.StatusCode);

        scans.Done(key);
        // As in BagQuery: a repeat answers with the bag as it is now.
        return result.Data is { Status: ArrivalBaggageStatus.Waiting }
            ? ApiResult<string>.Fail(Strings.BagChangedSince(bag.TagNumber, nameof(ArrivalBaggageStatus.Waiting)), result.StatusCode)
            : ApiResult<string>.Ok(Strings.BagUnloaded(bag.TagNumber), result.StatusCode);
    }

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColTag, 130, b => b.TagNumber),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColPassenger, 170, b => b.PassengerName),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColFlight, 90, b => $"{b.AirlineCode}{b.FlightNumber}"),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColDate, 80, b => b.FlightIataDate),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColOrigin, 70, b => b.Origin),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColStatus, 110, b => b.Status),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColWeight, 60, b => b.WeightKg, null, TextAlignment.End),
        GridColumn.Create<ArrivalBagSearchResultDto>(Strings.ColClass, 90, b => b.Class)
    ];
}
