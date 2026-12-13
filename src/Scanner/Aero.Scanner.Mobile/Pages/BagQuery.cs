using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Enums;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;

namespace Aero.Scanner.Mobile.Pages;

/// <summary>What the bag tag query, unload and force load pages share: the search call, the grid columns and the actions.</summary>
internal static class BagQuery
{
    /// <summary>Bags with this tag number. Several flights can carry the same tag, so the result is a list.</summary>
    public static Task<ApiResult<List<BagSearchResultDto>>> SearchAsync(ApiClient api, int flightId, string tag, CancellationToken ct)
    {
        var path = $"api/departure/bags/search?tagNumber={Uri.EscapeDataString(tag)}";
        if (flightId > 0) path += $"&flightId={flightId}";
        return api.GetPlainAsync<List<BagSearchResultDto>>(path, ct);
    }

    public static string Describe(object row) =>
        row is BagSearchResultDto b ? $"{b.TagNumber} · {b.PassengerName} · {b.AirlineCode}{b.FlightNumber} · {b.Status}" : string.Empty;

    public static Task<ApiResult<string>> LoadAsync(ApiClient api, AppConfig config, PendingScans scans, object row, int flightId,
        CancellationToken ct)
    {
        var bag = (BagSearchResultDto)row;
        return SendAsync(api, scans, bag, "load", $"{flightId}",
            scanId => new LoadBagRequest(config.HhtName.Trim(), flightId, scanId),
            DepartureBaggageStatus.Loaded, Strings.BagLoaded(bag.TagNumber), ct);
    }

    public static Task<ApiResult<string>> UnloadAsync(ApiClient api, AppConfig config, PendingScans scans, object row, int flightId,
        CancellationToken ct)
    {
        var bag = (BagSearchResultDto)row;
        return SendAsync(api, scans, bag, "unload", $"{flightId}",
            scanId => new UnloadBagRequest(config.HhtName.Trim(), flightId, scanId),
            DepartureBaggageStatus.UnLoaded, Strings.BagUnloaded(bag.TagNumber), ct);
    }

    public static Task<ApiResult<string>> ForceLoadAsync(ApiClient api, AppConfig config, PendingScans scans, object row,
        string? reasonCode, int flightId, CancellationToken ct)
    {
        var bag = (BagSearchResultDto)row;
        return SendAsync(api, scans, bag, "force-load", $"{flightId}:{reasonCode}",
            scanId => new ForceLoadBagRequest(reasonCode ?? string.Empty, config.HhtName.Trim(), flightId, scanId),
            DepartureBaggageStatus.ForceLoaded, Strings.BagForceLoaded(bag.TagNumber), ct);
    }

    private static async Task<ApiResult<string>> SendAsync(ApiClient api, PendingScans scans, BagSearchResultDto bag, string operation,
        string choices, Func<Guid, object> request, DepartureBaggageStatus expected, string done, CancellationToken ct)
    {
        var key = $"departure:{bag.BagId}";
        var result = await api.PostPlainAsync<BagSearchResultDto>(
            $"api/departure/bags/{bag.BagId}/{operation}", request(scans.IdFor(key, $"{operation}:{choices}")), ct);
        if (!result.Success)
            return ApiResult<string>.Fail(result.Error ?? Strings.ErrorRequestFailed, result.StatusCode);

        scans.Done(key);
        // A repeat of an action that was applied before answers with the bag as it is now, which may have changed since.
        return result.Data is { } now && now.Status != expected
            ? ApiResult<string>.Fail(Strings.BagChangedSince(bag.TagNumber, now.Status.ToString()), result.StatusCode)
            : ApiResult<string>.Ok(done, result.StatusCode);
    }

    public static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<BagSearchResultDto>(Strings.ColTag, 130, b => b.TagNumber),
        GridColumn.Create<BagSearchResultDto>(Strings.ColPassenger, 170, b => b.PassengerName),
        GridColumn.Create<BagSearchResultDto>(Strings.ColFlight, 90, b => $"{b.AirlineCode}{b.FlightNumber}"),
        GridColumn.Create<BagSearchResultDto>(Strings.ColDate, 80, b => b.FlightIataDate),
        GridColumn.Create<BagSearchResultDto>(Strings.ColDestination, 70, b => b.Destination),
        GridColumn.Create<BagSearchResultDto>(Strings.ColStatus, 110, b => b.Status),
        GridColumn.Create<BagSearchResultDto>(Strings.ColWeight, 60, b => b.WeightKg, null, TextAlignment.End),
        GridColumn.Create<BagSearchResultDto>(Strings.ColClass, 90, b => b.Class)
    ];
}
