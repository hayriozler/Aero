using Microsoft.JSInterop;

namespace Aero.Scanner.WebApp.Services;

/// <summary>
/// Scoped — persists user preferences in localStorage.
/// Manages the auto-refresh toggle and refresh interval.
/// </summary>
public sealed class UserSettingsService
{
    public static readonly int[] RefreshOptions = [5, 10, 20, 30, 60];

    public int  RefreshIntervalSeconds { get; private set; } = 30;
    public bool AutoRefreshEnabled     { get; private set; } = true;

    public event Action? OnSettingsChanged;

    public async Task LoadAsync(IJSRuntime js)
    {
        try
        {
            var interval = await js.InvokeAsync<string?>("brs.getStorageItem", "brs-refresh-interval");
            if (int.TryParse(interval, out var s) && RefreshOptions.Contains(s))
                RefreshIntervalSeconds = s;

            var auto = await js.InvokeAsync<string?>("brs.getStorageItem", "brs-auto-refresh");
            AutoRefreshEnabled = auto != "false";
        }
        catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException)
        {
            // Circuit disconnected; keep the defaults.
        }
    }

    public async Task SetRefreshIntervalAsync(IJSRuntime js, int seconds)
    {
        RefreshIntervalSeconds = seconds;
        await SetStorageAsync(js, "brs-refresh-interval", seconds.ToString());
        OnSettingsChanged?.Invoke();
    }

    public async Task SetAutoRefreshAsync(IJSRuntime js, bool enabled)
    {
        AutoRefreshEnabled = enabled;
        await SetStorageAsync(js, "brs-auto-refresh", enabled ? "true" : "false");
        OnSettingsChanged?.Invoke();
    }

    private static async Task SetStorageAsync(IJSRuntime js, string key, string value)
    {
        try
        {
            await js.InvokeVoidAsync("brs.setStorageItem", key, value);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException)
        {
            // Circuit disconnected; the in-memory value is already updated.
        }
    }
}
