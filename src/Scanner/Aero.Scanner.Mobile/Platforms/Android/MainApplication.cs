using Android.App;
using Android.Runtime;

namespace Aero.Scanner.Mobile.Platforms.Android;

// Debug builds talk to the local gateway over plain http (emulator host 10.0.2.2); release builds stay https only.
#if DEBUG
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
