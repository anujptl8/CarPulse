using CarPulse.Core.Models;

namespace CarPulse.App.Data;

public sealed class SettingsStore
{
    internal const string KeyActiveVehicle = "cp_active_vehicle_id";
    internal const string KeyOwnerName = "cp_owner_name";
    internal const string KeyCurrency = "cp_currency";
    internal const string KeyDistUnit = "cp_dist_unit";
    internal const string KeyVolUnit = "cp_vol_unit";
    internal const string KeyEffUnit = "cp_eff_unit";
    internal const string KeyTheme = "cp_theme";
    internal const string KeyDefaultFull = "cp_default_full_tank";
    internal const string KeyDefaultTrip = "cp_default_trip_mode";
    internal const string KeyThreeDec = "cp_show_three_decimals";
    internal const string KeyDateFmt = "cp_date_format";
    internal const string KeyRemDays = "cp_rem_due_days";
    internal const string KeyRemKm = "cp_rem_due_km";
    internal const string KeyOnline = "cp_enable_online";
    internal const string KeyAppLock = "cp_app_lock";
    internal const string KeyNotifications = "cp_notifications_enabled";
    internal const string KeyAutoBackup = "cp_auto_backup";
    internal const string KeyLastAutoBackup = "cp_last_auto_backup";

    public AppSettings Load() => new()
    {
        ActiveVehicleId = Preferences.Default.Get(KeyActiveVehicle, string.Empty),
        OwnerName = Preferences.Default.Get(KeyOwnerName, string.Empty),
        CurrencySymbol = Preferences.Default.Get(KeyCurrency, "₹"),
        DistanceUnit = (DistanceUnit)Preferences.Default.Get(KeyDistUnit, (int)DistanceUnit.Kilometers),
        VolumeUnit = (VolumeUnit)Preferences.Default.Get(KeyVolUnit, (int)VolumeUnit.Liters),
        EfficiencyUnit = (EfficiencyUnit)Preferences.Default.Get(KeyEffUnit, (int)EfficiencyUnit.KmPerLiter),
        ThemeMode = (AppThemeMode)Preferences.Default.Get(KeyTheme, (int)AppThemeMode.System),
        DefaultFullTank = Preferences.Default.Get(KeyDefaultFull, true),
        DefaultTripCounterMode = Preferences.Default.Get(KeyDefaultTrip, false),
        ShowThreeDecimals = Preferences.Default.Get(KeyThreeDec, false),
        DateFormat = Preferences.Default.Get(KeyDateFmt, "dd-MM-yyyy"),
        ReminderDueSoonDays = Preferences.Default.Get(KeyRemDays, 14),
        ReminderDueSoonKm = Preferences.Default.Get(KeyRemKm, 500.0),
        EnableOnlineLookups = Preferences.Default.Get(KeyOnline, true),
        AppLockEnabled = Preferences.Default.Get(KeyAppLock, false),
        NotificationsEnabled = Preferences.Default.Get(KeyNotifications, false),
        AutoBackupEnabled = Preferences.Default.Get(KeyAutoBackup, true),
        LastAutoBackupText = Preferences.Default.Get(KeyLastAutoBackup, string.Empty)
    };

    public void Save(AppSettings s)
    {
        Preferences.Default.Set(KeyActiveVehicle, s.ActiveVehicleId ?? string.Empty);
        Preferences.Default.Set(KeyOwnerName, s.OwnerName ?? string.Empty);
        Preferences.Default.Set(KeyCurrency, string.IsNullOrWhiteSpace(s.CurrencySymbol) ? "₹" : s.CurrencySymbol.Trim());
        Preferences.Default.Set(KeyDistUnit, (int)s.DistanceUnit);
        Preferences.Default.Set(KeyVolUnit, (int)s.VolumeUnit);
        Preferences.Default.Set(KeyEffUnit, (int)s.EfficiencyUnit);
        Preferences.Default.Set(KeyTheme, (int)s.ThemeMode);
        Preferences.Default.Set(KeyDefaultFull, s.DefaultFullTank);
        Preferences.Default.Set(KeyDefaultTrip, s.DefaultTripCounterMode);
        Preferences.Default.Set(KeyThreeDec, s.ShowThreeDecimals);
        Preferences.Default.Set(KeyDateFmt, string.IsNullOrWhiteSpace(s.DateFormat) ? "dd-MM-yyyy" : s.DateFormat);
        Preferences.Default.Set(KeyRemDays, Math.Max(1, s.ReminderDueSoonDays));
        Preferences.Default.Set(KeyRemKm, Math.Max(10, s.ReminderDueSoonKm));
        Preferences.Default.Set(KeyOnline, s.EnableOnlineLookups);
        Preferences.Default.Set(KeyAppLock, s.AppLockEnabled);
        Preferences.Default.Set(KeyNotifications, s.NotificationsEnabled);
        Preferences.Default.Set(KeyAutoBackup, s.AutoBackupEnabled);
        Preferences.Default.Set(KeyLastAutoBackup, s.LastAutoBackupText ?? string.Empty);
    }

    public void SaveLastAutoBackup(string text) =>
        Preferences.Default.Set(KeyLastAutoBackup, text ?? string.Empty);
}
