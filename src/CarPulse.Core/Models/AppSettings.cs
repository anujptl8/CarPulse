namespace CarPulse.Core.Models;

public sealed class AppSettings
{
    public string ActiveVehicleId { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string CurrencySymbol { get; set; } = "₹";
    public DistanceUnit DistanceUnit { get; set; } = DistanceUnit.Kilometers;
    public VolumeUnit VolumeUnit { get; set; } = VolumeUnit.Liters;
    public EfficiencyUnit EfficiencyUnit { get; set; } = EfficiencyUnit.KmPerLiter;
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public bool DefaultFullTank { get; set; } = true;
    public bool DefaultTripCounterMode { get; set; }
    public bool ShowThreeDecimals { get; set; }
    public string DateFormat { get; set; } = "dd-MM-yyyy";
    public int ReminderDueSoonDays { get; set; } = 14;
    public double ReminderDueSoonKm { get; set; } = 500;
    public bool AppLockEnabled { get; set; }
    public bool NotificationsEnabled { get; set; }
    public bool AutoBackupEnabled { get; set; } = true;
    public string LastAutoBackupText { get; set; } = string.Empty;
    public string LastCompleteBackupText { get; set; } = string.Empty;
    public bool TripLookupPlaceNames { get; set; } = true;
    public bool TripHidePrivacyZonesInApp { get; set; }
    public int TripStandstillMinutes { get; set; } = 15;
    public bool TripAutoClubEnabled { get; set; } = true;
    public double TripClubMaxLegKm { get; set; } = 20;
    public int TripClubMaxGapMinutes { get; set; } = 120;
    public int TripClubMaxSpanMinutes { get; set; } = 240;
}
