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
    internal const string KeyAppLock = "cp_app_lock";
    internal const string KeyNotifications = "cp_notifications_enabled";
    internal const string KeyAutoBackup = "cp_auto_backup";
    internal const string KeyLastAutoBackup = "cp_last_auto_backup";
    internal const string KeyLastCompleteBackup = "cp_last_complete_backup";
    internal const string KeyUpdateLastCheckUtc = "cp_update_last_check_utc";
    internal const string KeyUpdatePopupPostponed = "cp_update_popup_postponed";
    internal const string KeyUpdatePostponedUntilUtc = "cp_update_postponed_until_utc";
    internal const string KeyUpdateCachedJson = "cp_update_cached_json";
    internal const string KeyUpdateDownloadedPath = "cp_update_downloaded_path";
    internal const string KeyUpdateDownloadedVersion = "cp_update_downloaded_version";
    internal const string KeyUpdateETag = "cp_update_etag";
    internal const string KeyUpdateETagAppVersion = "cp_update_etag_app_ver";
    internal const string KeyTripLookupPlaceNames = "cp_trip_lookup_places";
    internal const string KeyTripHidePrivacyInApp = "cp_trip_hide_privacy_app";
    internal const string KeyTripStandstillMin = "cp_trip_standstill_min";
    internal const string KeyTripAutoClub = "cp_trip_auto_club";
    internal const string KeyTripClubMaxLegKm = "cp_trip_club_max_leg_km";
    internal const string KeyTripClubMaxGapMin = "cp_trip_club_max_gap_min";
    internal const string KeyTripClubMaxSpanMin = "cp_trip_club_max_span_min";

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
        AppLockEnabled = Preferences.Default.Get(KeyAppLock, false),
        NotificationsEnabled = Preferences.Default.Get(KeyNotifications, false),
        AutoBackupEnabled = Preferences.Default.Get(KeyAutoBackup, true),
        LastAutoBackupText = Preferences.Default.Get(KeyLastAutoBackup, string.Empty),
        LastCompleteBackupText = Preferences.Default.Get(KeyLastCompleteBackup, string.Empty),
        TripLookupPlaceNames = Preferences.Default.Get(KeyTripLookupPlaceNames, true),
        TripHidePrivacyZonesInApp = Preferences.Default.Get(KeyTripHidePrivacyInApp, false),
        TripStandstillMinutes = Preferences.Default.Get(KeyTripStandstillMin, 15),
        TripAutoClubEnabled = Preferences.Default.Get(KeyTripAutoClub, true),
        TripClubMaxLegKm = Preferences.Default.Get(KeyTripClubMaxLegKm, 20.0),
        TripClubMaxGapMinutes = Preferences.Default.Get(KeyTripClubMaxGapMin, 120),
        TripClubMaxSpanMinutes = Preferences.Default.Get(KeyTripClubMaxSpanMin, 240)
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
        Preferences.Default.Set(KeyAppLock, s.AppLockEnabled);
        Preferences.Default.Set(KeyNotifications, s.NotificationsEnabled);
        Preferences.Default.Set(KeyAutoBackup, s.AutoBackupEnabled);
        Preferences.Default.Set(KeyLastAutoBackup, s.LastAutoBackupText ?? string.Empty);
        Preferences.Default.Set(KeyLastCompleteBackup, s.LastCompleteBackupText ?? string.Empty);
        Preferences.Default.Set(KeyTripLookupPlaceNames, s.TripLookupPlaceNames);
        Preferences.Default.Set(KeyTripHidePrivacyInApp, s.TripHidePrivacyZonesInApp);
        Preferences.Default.Set(KeyTripStandstillMin, Math.Clamp(s.TripStandstillMinutes, 2, 120));
        Preferences.Default.Set(KeyTripAutoClub, s.TripAutoClubEnabled);
        Preferences.Default.Set(KeyTripClubMaxLegKm, Math.Clamp(s.TripClubMaxLegKm, 1, 100));
        Preferences.Default.Set(KeyTripClubMaxGapMin, Math.Clamp(s.TripClubMaxGapMinutes, 5, 360));
        Preferences.Default.Set(KeyTripClubMaxSpanMin, Math.Clamp(s.TripClubMaxSpanMinutes, 30, 720));
    }

    public void SaveLastAutoBackup(string text) =>
        Preferences.Default.Set(KeyLastAutoBackup, text ?? string.Empty);

    public void SaveLastCompleteBackup(string text) =>
        Preferences.Default.Set(KeyLastCompleteBackup, text ?? string.Empty);

    public DateTime? LoadUpdateLastCheckUtc()
    {
        var ticks = Preferences.Default.Get(KeyUpdateLastCheckUtc, 0L);
        return ticks > 0 ? new DateTime(ticks, DateTimeKind.Utc) : null;
    }

    public void SaveUpdateLastCheckUtc(DateTime utc) =>
        Preferences.Default.Set(KeyUpdateLastCheckUtc, utc.ToUniversalTime().Ticks);

    public void ClearLegacyUpdatePopupPostponed()
    {
        if (Preferences.Default.ContainsKey(KeyUpdatePopupPostponed))
            Preferences.Default.Remove(KeyUpdatePopupPostponed);
    }

    public DateTime? LoadUpdatePostponedUntilUtc()
    {
        var ticks = Preferences.Default.Get(KeyUpdatePostponedUntilUtc, 0L);
        return ticks > 0 ? new DateTime(ticks, DateTimeKind.Utc) : null;
    }

    public void SaveUpdatePostponedUntilUtc(DateTime? untilUtc)
    {
        if (untilUtc.HasValue)
            Preferences.Default.Set(KeyUpdatePostponedUntilUtc, untilUtc.Value.ToUniversalTime().Ticks);
        else
            Preferences.Default.Remove(KeyUpdatePostponedUntilUtc);
    }

    public string LoadUpdateCachedJson() =>
        Preferences.Default.Get(KeyUpdateCachedJson, string.Empty);

    public void SaveUpdateCachedJson(string json) =>
        Preferences.Default.Set(KeyUpdateCachedJson, json ?? string.Empty);

    public (string Path, string Version) LoadDownloadedUpdate() => (
        Preferences.Default.Get(KeyUpdateDownloadedPath, string.Empty),
        Preferences.Default.Get(KeyUpdateDownloadedVersion, string.Empty));

    public void SaveDownloadedUpdate(string path, string version)
    {
        Preferences.Default.Set(KeyUpdateDownloadedPath, path ?? string.Empty);
        Preferences.Default.Set(KeyUpdateDownloadedVersion, version ?? string.Empty);
    }

    public (string ETag, string AppVersion) LoadUpdateETag() => (
        Preferences.Default.Get(KeyUpdateETag, string.Empty),
        Preferences.Default.Get(KeyUpdateETagAppVersion, string.Empty));

    public void SaveUpdateETag(string etag, string appVersion)
    {
        Preferences.Default.Set(KeyUpdateETag, etag ?? string.Empty);
        Preferences.Default.Set(KeyUpdateETagAppVersion, appVersion ?? string.Empty);
    }
}
