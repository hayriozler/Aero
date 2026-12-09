using Android.App;
using Android.Content;

namespace Aero.Scanner.Mobile.Platforms.Android;

/// <summary>Starts the app when the handheld has finished booting (or the app was updated).</summary>
[BroadcastReceiver(Enabled = true, Exported = true, DirectBootAware = false)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        var launch = new Intent(context, typeof(MainActivity));
        launch.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(launch);
    }
}
