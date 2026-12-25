using Android.App;
using Android.Content;
using CarPulse.App.Data;

namespace CarPulse.App.Platforms.Android;

[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent?.Action != Intent.ActionBootCompleted) return;
        if (Preferences.Default.Get(SettingsStore.KeyNotifications, false))
        {
            LocalNotificationService.ScheduleDailyCheck(context, true, forceReschedule: true);
        }
    }
}
