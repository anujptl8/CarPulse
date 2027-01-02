using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Activity;
using CarPulse.App.Data;
using CarPulse.App.Views;

namespace CarPulse.App;

[Activity(
    Name = "com.carpulse.app.MainActivity",
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[MetaData("android.app.shortcuts", Resource = "@xml/shortcuts")]
public class MainActivity : MauiAppCompatActivity
{
    public static MainActivity? Current { get; private set; }
    public static bool IsInForeground { get; private set; }
    private static DateTime? _lastPausedUtc;
    private static string? _pendingDeepLinkRoute;

    public static string? ConsumePendingDeepLink()
    {
        var r = _pendingDeepLinkRoute;
        _pendingDeepLinkRoute = null;
        return r;
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Current = this;
        base.OnCreate(savedInstanceState);
        OnBackPressedDispatcher.AddCallback(this, new BackToHomeCallback(this));
        Platforms.Android.LocalNotificationService.EnsureChannel(this);
        if (savedInstanceState == null)
            HandleDeepLinkIntent(Intent);
    }

    private sealed class BackToHomeCallback(MainActivity activity) : OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed()
        {
            if (!App.IsLocked && Shell.Current is AppShell shell && shell.HandleBackToHome())
                return;

            Enabled = false;
            try
            {
                activity.OnBackPressedDispatcher.OnBackPressed();
            }
            finally
            {
                Enabled = true;
            }
        }
    }

    protected override void OnResume()
    {
        Current = this;
        IsInForeground = true;
        base.OnResume();

        // Re-lock only if App Lock is enabled, device can still authenticate, and app was backgrounded > 60s.
        if (Preferences.Default.Get(SettingsStore.KeyAppLock, false) &&
            Platforms.Android.BiometricLockService.CanAuthenticate(this) &&
            _lastPausedUtc.HasValue &&
            (DateTime.UtcNow - _lastPausedUtc.Value).TotalSeconds > 60)
        {
            _lastPausedUtc = null;
            App.TriggerUnlockPrompt();
        }
        else if (!string.IsNullOrEmpty(_pendingDeepLinkRoute) && !App.IsLocked && Shell.Current != null)
        {
            var route = ConsumePendingDeepLink();
            if (route != null)
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    if (route == "__TAB_TRIPS__" && Shell.Current is AppShell appShell)
                        appShell.NavigateToTrips();
                    else
                        await Shell.Current.GoToAsync(route);
                });
            }
        }
    }

    protected override void OnPause()
    {
        IsInForeground = false;
        _lastPausedUtc = DateTime.UtcNow;
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        Platforms.Android.BiometricLockService.CancelActive();
        if (ReferenceEquals(Current, this)) Current = null;
        base.OnDestroy();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        HandleDeepLinkIntent(intent);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        Platforms.Android.CompanionDeviceHelper.HandleActivityResult(this, requestCode, resultCode, data);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == 9001 &&
            grantResults.Length > 0 &&
            grantResults[0] == Permission.Granted &&
            Preferences.Default.Get(SettingsStore.KeyNotifications, false))
        {
            var state = IPlatformApplication.Current?.Services.GetService<Services.AppStateService>();
            if (state != null)
                _ = state.SyncWidgetAndRemindersAsync(forceNotification: true);
        }
    }

    private void HandleDeepLinkIntent(Intent? intent)
    {
        var uri = intent?.DataString;
        if (string.IsNullOrWhiteSpace(uri)) return;

        var route = uri switch
        {
            "carpulse://add-fuel" => nameof(FuelEntryEditorPage),
            "carpulse://add-expense" => nameof(ExpenseEditorPage),
            "carpulse://reminders" => nameof(RemindersPage),
            "carpulse://trips" => "__TAB_TRIPS__",
            _ => null
        };

        // Clear URI so config changes / recents relaunch never replay the deep link.
        intent?.SetData(null);
        if (route == null) return;

        var needsLock = Preferences.Default.Get(SettingsStore.KeyAppLock, false) &&
                        Platforms.Android.BiometricLockService.CanAuthenticate(this) &&
                        (App.IsLocked || (_lastPausedUtc.HasValue && (DateTime.UtcNow - _lastPausedUtc.Value).TotalSeconds > 60));

        if (needsLock)
        {
            _pendingDeepLinkRoute = route;
            return;
        }

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            for (int i = 0; i < 20 && (Shell.Current == null || App.IsLocked); i++)
                await Task.Delay(100);

            if (App.IsLocked)
            {
                _pendingDeepLinkRoute = route;
                return;
            }
            if (route == "__TAB_TRIPS__" && Shell.Current is AppShell appShell)
                appShell.NavigateToTrips();
            else if (Shell.Current != null)
                await Shell.Current.GoToAsync(route);
        });
    }
}
