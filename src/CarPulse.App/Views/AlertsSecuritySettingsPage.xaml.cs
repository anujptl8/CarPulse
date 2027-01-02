using CarPulse.App.Services;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class AlertsSecuritySettingsPage : ContentPage
{
    private readonly AppStateService _state;
    private bool _loading;

    public AlertsSecuritySettingsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _loading = true;
        try
        {
            var s = _state.Settings;
            RemDaysEntry.Text = s.ReminderDueSoonDays.ToString();
            RemKmEntry.Text = UnitConverter.FromKm(s.ReminderDueSoonKm, s.DistanceUnit).ToString("0");
            RemKmLeadLabel.Text = $"Odo lead ({UnitConverter.DistanceLabel(s.DistanceUnit)})";
            NotificationsSwitch.IsToggled = s.NotificationsEnabled;
            AppLockSwitch.IsToggled = s.AppLockEnabled;
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnEntryUnfocused(object? sender, FocusEventArgs e)
    {
        if (_loading) return;
        var s = _state.Settings;
        if (int.TryParse(RemDaysEntry.Text?.Trim(), out var rd) && rd > 0)
            s.ReminderDueSoonDays = rd;
        if (NumberParser.ParseFlexibleDouble(RemKmEntry.Text) is > 0 and var rkm)
            s.ReminderDueSoonKm = UnitConverter.ToKm(rkm, s.DistanceUnit);
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: true, triggerAutoBackup: false);
    }

    private void OnNotificationsToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading) return;
        if (e.Value) Platforms.Android.LocalNotificationService.RequestPermissionIfNeeded();
        var s = _state.Settings;
        s.NotificationsEnabled = e.Value;
        _state.SaveSettings(s, scheduleNotifications: true, triggerSync: false, triggerAutoBackup: false);
        if (e.Value && Platforms.Android.LocalNotificationService.HasPermission(Platform.AppContext))
            _ = _state.SyncWidgetAndRemindersAsync(forceNotification: true);
    }

    private async void OnAppLockToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading) return;
        if (e.Value && !Platforms.Android.BiometricLockService.CanAuthenticate(Platform.AppContext))
        {
            _loading = true;
            AppLockSwitch.IsToggled = false;
            _loading = false;
            await DisplayAlertAsync("Lock Unavailable", "Enroll a fingerprint or screen lock in Android Settings first.", "OK");
            return;
        }
        var s = _state.Settings;
        s.AppLockEnabled = e.Value;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: false, triggerAutoBackup: false);
    }
}
