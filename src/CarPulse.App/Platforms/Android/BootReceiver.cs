using Android.App;
using Android.Content;
using CarPulse.App.Data;

namespace CarPulse.App.Platforms.Android;

[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null) return;
        if (intent?.Action != Intent.ActionBootCompleted && intent?.Action != Intent.ActionMyPackageReplaced)
            return;

        if (Preferences.Default.Get(SettingsStore.KeyNotifications, false))
            LocalNotificationService.ScheduleDailyCheck(context, true, forceReschedule: true);

        CompanionDeviceHelper.StartObservingAllWatched(context);
        AutoStartPreferences.LogEvent(intent.Action == Intent.ActionBootCompleted
            ? "Boot completed → refreshed BT presence"
            : "App updated → refreshed BT presence");
    }
}
