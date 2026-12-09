using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

public partial class DeviceQueryPage : GridPage
{
    public DeviceQueryPage(ApiClient api, AppConfig config) : base(
        GridViewModel.For(Strings.MenuDeviceQuery, api, needsFlight: false,
            (a, _, ct) => LoadAsync(a, config, ct)),
        Columns())
        => InitializeComponent();

    // Airport operators and ramp supervisors see every terminal. Everyone else is not allowed to list them (403), so they
    // get their own device: from the server when it is registered for their company, otherwise just the device number
    // from this handheld's settings. Every user can therefore at least see their HHT number.
    private static async Task<ApiResult<List<HandheldTerminalDto>>> LoadAsync(ApiClient api, AppConfig config, CancellationToken ct)
    {
        var all = await api.GetPlainAsync<List<HandheldTerminalDto>>("api/hht", ct);
        if (all.Success || all.StatusCode != 403)
            return all;

        var own = await api.GetPlainAsync<HandheldTerminalDto>($"api/hht/device/{Uri.EscapeDataString(config.HhtName.Trim())}", ct);
        if (own.Success && own.Data is { } terminal)
            return ApiResult<List<HandheldTerminalDto>>.Ok([terminal], own.StatusCode);
        if (own.StatusCode is not (403 or 404))
            return ApiResult<List<HandheldTerminalDto>>.Fail(own.Error ?? Strings.ErrorRequestFailed, own.StatusCode);

        var local = new HandheldTerminalDto(0, config.HhtName.Trim().ToUpperInvariant(), string.Empty, null, null, null, null, null, default);
        return ApiResult<List<HandheldTerminalDto>>.Ok([local]);
    }

    private static IReadOnlyList<GridColumn> Columns() =>
    [
        GridColumn.Create<HandheldTerminalDto>(Strings.ColDevice, 130, d => d.DeviceId),
        GridColumn.Create<HandheldTerminalDto>(Strings.ColName, 150, d => d.Name),
        GridColumn.Create<HandheldTerminalDto>(Strings.ColSerial, 130, d => d.SerialNumber),
        GridColumn.Create<HandheldTerminalDto>(Strings.ColModel, 110, d => d.Model),
        GridColumn.Create<HandheldTerminalDto>(Strings.ColCompany, 150, d => d.AssignedCompanyName ?? d.AssignedCompanyCode),
        GridColumn.Create<HandheldTerminalDto>(Strings.ColAssigned, 140, d => d.AssignedAt?.ToLocalTime(), "dd.MM.yyyy HH:mm")
    ];
}
