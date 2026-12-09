using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Aero.Scanner.Mobile.Controls;

namespace Aero.Scanner.Mobile.Platforms.Android;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
                           ConfigChanges.UiMode | ConfigChanges.ScreenLayout |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetFullScreen();
    }

    // The handheld's up / down / enter keys drive the menu lists of the current page.
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is { Action: KeyEventActions.Down } && Shell.Current?.CurrentPage is IKeyNavigable page)
        {
            MenuKey? key = e.KeyCode switch
            {
                Keycode.DpadUp => MenuKey.Up,
                Keycode.DpadDown => MenuKey.Down,
                Keycode.DpadCenter or Keycode.Enter or Keycode.NumpadEnter => MenuKey.Enter,
                _ => null
            };
            if (key is { } k && page.HandleKey(k)) return true;
        }
        return base.DispatchKeyEvent(e);
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus) SetFullScreen();
    }

    private void SetFullScreen()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            Window?.InsetsController?.Hide(
                WindowInsets.Type.StatusBars() |
                WindowInsets.Type.NavigationBars());
        }
        else
        {
            Window!.DecorView.SystemUiFlags =
                SystemUiFlags.Fullscreen |
                SystemUiFlags.HideNavigation |
                SystemUiFlags.ImmersiveSticky |
                SystemUiFlags.LayoutFullscreen |
                SystemUiFlags.LayoutHideNavigation |
                SystemUiFlags.LayoutStable;
        }
    }
}
