using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;

namespace Aero.Scanner.Mobile.ViewModels;

public sealed class MainMenuPageViewModel(MainMenuViewModel mainVm, AppConfig config, ApiClient api) : BaseViewModel
{
    private readonly AppConfig _config = config;

    public IReadOnlyList<MenuItemViewModel> MenuItems => _mainVm.MenuItems;

    private bool _isExitOverlayVisible;
    public bool IsExitOverlayVisible
    {
        get => _isExitOverlayVisible;
        set => SetField(ref _isExitOverlayVisible, value);
    }

    private string _exitPassword = string.Empty;
    public string ExitPassword
    {
        get => _exitPassword;
        set => SetField(ref _exitPassword, value);
    }

    private string _exitPasswordError = string.Empty;
    public string ExitPasswordError
    {
        get => _exitPasswordError;
        set
        {
            SetField(ref _exitPasswordError, value);
            OnPropertyChanged(nameof(HasExitPasswordError));
        }
    }

    public bool HasExitPasswordError => !string.IsNullOrEmpty(_exitPasswordError);

    // Translatable labels
    public string AppTitle => Strings.AppTitle;
    public string ExitPasswordTitle => Strings.ExitPasswordTitle;
    public string ExitPasswordHint => Strings.ExitPasswordHint;
    public string ConfirmLabel => Strings.ExitConfirm;
    public string CancelLabel => Strings.ExitCancel;
    public string DeviceName => _config.HhtName;
    public string StatusText => $"{_config.HhtName} · {_config.GatewayUrl}";

    public Command ShowExitOverlayCommand => new(() =>
    {
        ExitPassword = string.Empty;
        ExitPasswordError = string.Empty;
        IsExitOverlayVisible = true;
    });

    public Command CancelExitCommand => new(() =>
    {
        ExitPassword = string.Empty;
        ExitPasswordError = string.Empty;
        IsExitOverlayVisible = false;
    });

    // The password is checked on the server (ExitPassword setting); the app holds no copy of it.
    public Command ConfirmExitCommand => new(async () =>
    {
        if (_checkingExit || string.IsNullOrEmpty(ExitPassword)) return;
        _checkingExit = true;
        try
        {
            ExitPasswordError = string.Empty;
            var result = await api.CheckExitPasswordAsync(ExitPassword);
            if (result is { Success: true, Data: true })
            {
                Application.Current!.Quit();
                return;
            }
            ExitPasswordError = result.Success ? Strings.ExitPasswordWrong : result.Error ?? Strings.ErrorRequestFailed;
            ExitPassword = string.Empty;
        }
        finally { _checkingExit = false; }
    });

    private bool _checkingExit;

    private readonly MainMenuViewModel _mainVm = mainVm;

    public void RefreshLabels()
    {
        OnPropertyChanged(nameof(AppTitle));
        OnPropertyChanged(nameof(ExitPasswordTitle));
        OnPropertyChanged(nameof(ExitPasswordHint));
        OnPropertyChanged(nameof(ConfirmLabel));
        OnPropertyChanged(nameof(CancelLabel));
        OnPropertyChanged(nameof(MenuItems));
    }
}
