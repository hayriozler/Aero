using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;

namespace Aero.Scanner.Mobile.ViewModels;

public sealed class LoginViewModel : BaseViewModel
{
    private readonly AuthService _auth;
    private readonly AppConfig _config;

    public LoginViewModel(AuthService auth, AppConfig config)
    {
        _auth = auth;
        _config = config;
        SignInCommand = new Command(async () => await SignInAsync(), () => !IsBusy);
    }

    public Command SignInCommand { get; }

    private string _username = string.Empty;
    public string Username { get => _username; set => SetField(ref _username, value); }

    private string _password = string.Empty;
    public string Password { get => _password; set => SetField(ref _password, value); }

    private string _error = string.Empty;
    public string Error
    {
        get => _error;
        private set { if (SetField(ref _error, value)) OnPropertyChanged(nameof(HasError)); }
    }
    public bool HasError => !string.IsNullOrEmpty(_error);

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetField(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            SignInCommand.ChangeCanExecute();
        }
    }
    public bool IsIdle => !_isBusy;

    private string _busyText = string.Empty;
    public string BusyText { get => _busyText; private set => SetField(ref _busyText, value); }

    public string Title => Strings.LoginTitle;
    public string UsernameLabel => Strings.LoginUsername;
    public string PasswordLabel => Strings.LoginPassword;
    public string ButtonLabel => HasDeviceAccount ? Strings.LoginRetry : Strings.LoginButton;

    /// <summary>The device has its own account in the settings: nobody types a user name or password.</summary>
    public bool HasDeviceAccount => _config.HasDeviceAccount;
    public bool ShowForm => !HasDeviceAccount;

    /// <summary>On start-up: go straight to the menu when a stored session is still valid.</summary>
    public async Task TryRestoreAsync()
    {
        IsBusy = true;
        BusyText = Strings.LoginChecking;
        try
        {
            if (await _auth.RestoreAsync())
            {
                await Shell.Current.GoToAsync("//MainMenu");
                return;
            }

            // No usable session: sign in with the device account (the form stays hidden unless that fails).
            if (HasDeviceAccount) await SignInAsync();
        }
        finally { IsBusy = false; }
    }

    private async Task SignInAsync()
    {
        Error = string.Empty;
        var username = HasDeviceAccount ? _config.DeviceUsername! : Username;
        var password = HasDeviceAccount ? _config.DevicePassword! : Password;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            Error = Strings.LoginRequired;
            return;
        }

        IsBusy = true;
        BusyText = string.Empty;
        try
        {
            var result = await _auth.LoginAsync(username, password);
            if (!result.Success)
            {
                Error = result.Error ?? Strings.ErrorRequestFailed;
                Password = string.Empty;
                return;
            }

            Password = string.Empty;
            await Shell.Current.GoToAsync("//MainMenu");
        }
        finally { IsBusy = false; }
    }
}
