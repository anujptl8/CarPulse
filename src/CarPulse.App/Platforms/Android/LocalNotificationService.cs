using Android.App;
using Android.Content;
using Android.Content.PM;

namespace CarPulse.App.Platforms.Android;

public static class LocalNotificationService
{
    public const string ChannelId = "carpulse_reminders";
    public const string PrefSummaryTitle = "cp_rem_notif_title";
    public const string PrefSummaryBody = "cp_rem_notif_body";
    public const string PrefSummaryDigest = "cp_rem_notif_digest";
    private const int NotificationId = 4100;
    private const int AlarmRequestCode = 4101;

    public static void EnsureChannel(Context context)
    {
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager mgr)
            return;

        if (mgr.GetNotificationChannel(ChannelId) != null) return;
        var channel = new NotificationChannel(ChannelId, "Maintenance Reminders", NotificationImportance.Default)
        {
            Description = "Offline alerts for due or overdue vehicle maintenance"
        };
        mgr.CreateNotificationChannel(channel);
    }

    public static bool HasPermission(Context context) =>
        context.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) == Permission.Granted;

    public static void RequestPermissionIfNeeded()
    {
        var activity = MainActivity.Current;
        if (activity == null) return;
        if (!HasPermission(activity))
        {
            activity.RequestPermissions([global::Android.Manifest.Permission.PostNotifications], 9001);
        }
    }

    public static void ScheduleDailyCheck(Context context, bool enabled, bool forceReschedule = false)
    {
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarm)
            return;

        var intent = new Intent(context, typeof(ReminderCheckReceiver));

        if (!enabled)
        {
            var existing = PendingIntent.GetBroadcast(context, AlarmRequestCode, intent, PendingIntentFlags.Immutable | PendingIntentFlags.NoCreate);
            if (existing != null) alarm.Cancel(existing);
            existing?.Cancel();
            return;
        }

        if (!forceReschedule)
        {
            var already = PendingIntent.GetBroadcast(context, AlarmRequestCode, intent, PendingIntentFlags.Immutable | PendingIntentFlags.NoCreate);
            if (already != null) return;
        }

        var pending = PendingIntent.GetBroadcast(context, AlarmRequestCode, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (pending == null) return;

        EnsureChannel(context);
        var triggerAt = Java.Lang.JavaSystem.CurrentTimeMillis() + (long)TimeSpan.FromHours(12).TotalMilliseconds;
        alarm.SetInexactRepeating(AlarmType.RtcWakeup, triggerAt, AlarmManager.IntervalDay, pending);
    }

    public static void SaveSnapshotAndMaybeNotify(Context context, bool enabled, int dueOrOverdueCount, string summaryText, string digest, bool forceShow = false)
    {
        Preferences.Default.Set(PrefSummaryTitle, dueOrOverdueCount == 1 ? "1 Car Pulse Reminder Due" : $"{dueOrOverdueCount} Car Pulse Reminders Due");
        Preferences.Default.Set(PrefSummaryBody, summaryText);

        if (dueOrOverdueCount <= 0)
        {
            // Clear digest so a future reminder with the same id:status will notify again.
            Preferences.Default.Set(PrefSummaryDigest, string.Empty);
            return;
        }

        if (!enabled || !HasPermission(context))
            return;

        var lastDigest = Preferences.Default.Get(PrefSummaryDigest, string.Empty);
        if (!forceShow && string.Equals(lastDigest, digest, StringComparison.Ordinal))
            return;

        Preferences.Default.Set(PrefSummaryDigest, digest);
        Post(context, Preferences.Default.Get(PrefSummaryTitle, "Car Pulse Reminder"), summaryText);
    }

    public static void Post(Context context, string title, string body)
    {
        if (!HasPermission(context)) return;
        EnsureChannel(context);

        var openIntent = new Intent(context, typeof(MainActivity));
        openIntent.SetAction(Intent.ActionView);
        openIntent.SetData(global::Android.Net.Uri.Parse("carpulse://reminders"));
        openIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var pending = PendingIntent.GetActivity(context, 4102, openIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var builder = new Notification.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_carpulse)
            .SetContentTitle(title)
            .SetContentText(body)
            .SetStyle(new Notification.BigTextStyle().BigText(body))
            .SetAutoCancel(true);

        if (pending != null)
            builder.SetContentIntent(pending);

        if (context.GetSystemService(Context.NotificationService) is NotificationManager mgr)
            mgr.Notify(NotificationId, builder.Build());
    }
}
