using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

/// <summary>The handheld devices as cards in the style of the flight card, instead of a plain table.</summary>
public partial class DeviceQueryPage : ContentPage
{
    private readonly GridViewModel _vm;

    public DeviceQueryPage(ApiClient api, AppConfig config)
    {
        InitializeComponent();
        _vm = GridViewModel.For(Strings.MenuDeviceQuery, api, needsFlight: false,
            (a, _, ct) => LoadCardsAsync(a, config, ct));
        BindingContext = _vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Cancel();
    }

    private static async Task<ApiResult<List<DeviceCard>>> LoadCardsAsync(ApiClient api, AppConfig config, CancellationToken ct)
    {
        var result = await LoadAsync(api, config, ct);
        return result.Success
            ? ApiResult<List<DeviceCard>>.Ok((result.Data ?? []).Select(DeviceCard.From).ToList(), result.StatusCode)
            : ApiResult<List<DeviceCard>>.Fail(result.Error ?? Strings.ErrorRequestFailed, result.StatusCode);
    }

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
}

/// <summary>What one device card shows. Empty values hide their part of the card.</summary>
public sealed record DeviceCard(
    string DeviceId, string Name, string Details, string Company, string AssignedLabel, string Assigned)
{
    public bool HasName => Name.Length > 0;
    public bool HasDetails => Details.Length > 0;
    public bool HasCompany => Company.Length > 0;
    public bool HasAssigned => Assigned.Length > 0;

    public static DeviceCard From(HandheldTerminalDto d) => new(
        d.DeviceId,
        d.Name,
        string.Join(" • ", new[] { d.Model, d.SerialNumber }.Where(s => !string.IsNullOrWhiteSpace(s))),
        d.AssignedCompanyName ?? d.AssignedCompanyCode ?? string.Empty,
        Strings.ColAssigned,
        d.AssignedAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? string.Empty);
}
