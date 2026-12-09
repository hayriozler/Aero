using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

public partial class LoginPage : ContentPage
{
    private readonly LoginViewModel _vm;
    private bool _restoreTried;

    public LoginPage(LoginViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Only on the first appearance: returning here after a sign-out must show the form.
        // A device with its own account signs in again by itself whenever the session ended.
        if (_restoreTried && !_vm.HasDeviceAccount) return;
        _restoreTried = true;
        await _vm.TryRestoreAsync();
    }

    protected override bool OnBackButtonPressed() => true;
}
