using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

public partial class MainMenuPage : ContentPage, IKeyNavigable
{
    private readonly MainMenuPageViewModel _vm;

    public MainMenuPage(MainMenuViewModel menuVm, AppConfig config, AuthService auth)
    {
        InitializeComponent();
        _vm = new MainMenuPageViewModel(menuVm, config, auth);
        BindingContext = _vm;
    }

    public bool HandleKey(MenuKey key) => !_vm.IsExitOverlayVisible && MenuKeyboard.Handle(MenuList, key);

    protected override bool OnBackButtonPressed()
    {
        _vm.ShowExitOverlayCommand.Execute(null);
        return true;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Strings.LanguageChanged += RefreshBindings;
        MenuKeyboard.SelectFirst(MenuList);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Strings.LanguageChanged -= RefreshBindings;
    }

    private void RefreshBindings() => _vm.RefreshLabels();
}
