using System.Globalization;
using System.Text;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class SettingsPage : ContentPage
{
    private readonly AppStateService _state;
    private bool _loadingPrefs;

    public SettingsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        LoadPrefs();
    }

    private void LoadPrefs()
    {
        _loadingPrefs = true;
        try
        {
            var s = _state.Settings;
            OwnerEntry.Text = s.OwnerName;
            CurrencyEntry.Text = s.CurrencySymbol;
            DistPicker.SelectedIndex = (int)s.DistanceUnit;
            VolPicker.SelectedIndex = (int)s.VolumeUnit;
            EffPicker.SelectedIndex = (int)s.EfficiencyUnit;
            ThemePicker.SelectedIndex = (int)s.ThemeMode;
            DateFmtPicker.SelectedItem = s.DateFormat;
            if (DateFmtPicker.SelectedIndex < 0) DateFmtPicker.SelectedIndex = 0;
            ThreeDecSwitch.IsToggled = s.ShowThreeDecimals;
            DefaultFullSwitch.IsToggled = s.DefaultFullTank;
            DefaultTripSwitch.IsToggled = s.DefaultTripCounterMode;
            RemDaysEntry.Text = s.ReminderDueSoonDays.ToString();
            RemKmEntry.Text = UnitConverter.FromKm(s.ReminderDueSoonKm, s.DistanceUnit).ToString("0");
            RemKmLeadLabel.Text = $"Odo lead ({UnitConverter.DistanceLabel(s.DistanceUnit)})";
            AppLockSwitch.IsToggled = s.AppLockEnabled;
            NotificationsSwitch.IsToggled = s.NotificationsEnabled;
            AutoBackupSwitch.IsToggled = s.AutoBackupEnabled;
            AutoBackupStatusLabel.Text = string.IsNullOrWhiteSpace(s.LastAutoBackupText)
                ? "Mirrors rotating JSON backups into Documents/CarPulse/backups/."
                : $"Last backup: {s.LastAutoBackupText}";
            OnlineSwitch.IsToggled = s.EnableOnlineLookups;

            var online = s.EnableOnlineLookups && _state.Online.IsConnected;
            NetworkStatusLabel.Text = online
                ? "Online — on-demand VIN lookup available (no ads, tracking, or sync)."
                : "Offline — all features work locally; VIN lookup waits for internet.";

            var androidVer = global::Android.OS.Build.VERSION.Release ?? "16";
            var sdk = (int)global::Android.OS.Build.VERSION.SdkInt;
            var abi = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant() == "arm64" ? "arm64-v8a" : System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
            AboutLabel.Text = $"Car Pulse v{AppInfo.Current.VersionString} · Developed by Blue\nAndroid {androidVer} (API {sdk}) · {abi}";
        }
        finally
        {
            _loadingPrefs = false;
        }
    }

    private void PersistSettings()
    {
        if (_loadingPrefs) return;
        var s = _state.Settings;
        var prevDistUnit = s.DistanceUnit;
        s.OwnerName = OwnerEntry.Text?.Trim() ?? string.Empty;
        s.CurrencySymbol = string.IsNullOrWhiteSpace(CurrencyEntry.Text) ? "₹" : CurrencyEntry.Text.Trim();
        if (NumberParser.ParseFlexibleDouble(RemKmEntry.Text) is > 0 and var rkm)
        {
            var prevRounded = Math.Round(UnitConverter.FromKm(s.ReminderDueSoonKm, prevDistUnit));
            if (Math.Abs(rkm - prevRounded) > 0.001)
                s.ReminderDueSoonKm = UnitConverter.ToKm(rkm, prevDistUnit);
        }
        if (DistPicker.SelectedIndex >= 0) s.DistanceUnit = (DistanceUnit)DistPicker.SelectedIndex;
        if (VolPicker.SelectedIndex >= 0) s.VolumeUnit = (VolumeUnit)VolPicker.SelectedIndex;
        if (EffPicker.SelectedIndex >= 0) s.EfficiencyUnit = (EfficiencyUnit)EffPicker.SelectedIndex;
        if (ThemePicker.SelectedIndex >= 0) s.ThemeMode = (AppThemeMode)ThemePicker.SelectedIndex;
        if (DateFmtPicker.SelectedItem is string df && !string.IsNullOrWhiteSpace(df)) s.DateFormat = df;
        s.ShowThreeDecimals = ThreeDecSwitch.IsToggled;
        s.DefaultFullTank = DefaultFullSwitch.IsToggled;
        s.DefaultTripCounterMode = DefaultTripSwitch.IsToggled;
        if (int.TryParse(RemDaysEntry.Text?.Trim(), out var rd) && rd > 0) s.ReminderDueSoonDays = rd;
        if (s.DistanceUnit != prevDistUnit)
        {
            _loadingPrefs = true;
            RemKmLeadLabel.Text = $"Odo lead ({UnitConverter.DistanceLabel(s.DistanceUnit)})";
            RemKmEntry.Text = UnitConverter.FromKm(s.ReminderDueSoonKm, s.DistanceUnit).ToString("0");
            _loadingPrefs = false;
        }
        s.EnableOnlineLookups = OnlineSwitch.IsToggled;
        s.AutoBackupEnabled = AutoBackupSwitch.IsToggled;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: true, triggerAutoBackup: false);
    }

    private void OnSettingEntryUnfocused(object? sender, FocusEventArgs e) => PersistSettings();
    private void OnPreferenceChanged(object? sender, EventArgs e) => PersistSettings();
    private void OnPreferenceToggled(object? sender, ToggledEventArgs e) => PersistSettings();

    private async void OnAppLockToggled(object? sender, ToggledEventArgs e)
    {
        if (_loadingPrefs) return;
        if (e.Value && !Platforms.Android.BiometricLockService.CanAuthenticate(Platform.AppContext))
        {
            _loadingPrefs = true;
            AppLockSwitch.IsToggled = false;
            _loadingPrefs = false;
            await DisplayAlertAsync("Lock Unavailable", "Enroll a fingerprint or screen lock in Android Settings first.", "OK");
            return;
        }
        var s = _state.Settings;
        s.AppLockEnabled = e.Value;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: false, triggerAutoBackup: false);
    }

    private void OnNotificationsToggled(object? sender, ToggledEventArgs e)
    {
        if (_loadingPrefs) return;
        if (e.Value) Platforms.Android.LocalNotificationService.RequestPermissionIfNeeded();
        var s = _state.Settings;
        s.NotificationsEnabled = e.Value;
        _state.SaveSettings(s, scheduleNotifications: true, triggerSync: false, triggerAutoBackup: false);
        if (e.Value && Platforms.Android.LocalNotificationService.HasPermission(Platform.AppContext))
            _ = _state.SyncWidgetAndRemindersAsync(forceNotification: true);
    }

    private async void OnBackupNowClicked(object? sender, EventArgs e)
    {
        var loc = await _state.TriggerAutoBackupAsync();
        if (!string.IsNullOrWhiteSpace(loc))
        {
            AutoBackupStatusLabel.Text = $"Last backup: {_state.Settings.LastAutoBackupText}";
            await DisplayAlertAsync("Backup Saved", $"Saved offline backup to:\n{loc}", "OK");
        }
        else
        {
            await DisplayAlertAsync("Backup Failed", "Could not write backup file.", "OK");
        }
    }

    private async void OnExportJsonClicked(object? sender, EventArgs e)
    {
        var backup = await _state.Database.ExportBackupAsync(_state.Settings);
        await ShareTextFileAsync($"carpulse_backup_{DateTime.Now:yyyyMMdd_HHmm}.json", BackupService.Serialize(backup), "Car Pulse JSON Backup");
    }

    private async void OnRestoreJsonClicked(object? sender, EventArgs e)
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select Car Pulse JSON backup" });
            if (picked == null) return;

            var confirm = await DisplayAlertAsync("Restore Backup", "This replaces all current local vehicles, fuel logs, service logs, and reminders with the selected backup. Continue?", "Restore", "Cancel");
            if (!confirm) return;

            await using var stream = await picked.OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var backup = BackupService.Deserialize(await reader.ReadToEndAsync());
            await _state.Database.RestoreBackupAsync(backup);
            if (backup.Settings != null)
            {
                backup.Settings.LastAutoBackupText = _state.Settings.LastAutoBackupText;
                _state.SaveSettings(backup.Settings, scheduleNotifications: true, triggerSync: false, triggerAutoBackup: false);
            }
            await _state.EnsureActiveVehicleAsync();
            LoadPrefs();
            _state.NotifyDataChanged(dataMutated: false);
            await DisplayAlertAsync("Restored", $"Imported {backup.Vehicles.Count} vehicle(s), {backup.FuelEntries.Count} fuel log(s), and {backup.ExpenseEntries.Count} record(s).", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Restore Failed", ex.Message, "OK");
        }
    }

    private async void OnExportFuelCsvClicked(object? sender, EventArgs e)
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var entries = FuelEfficiencyCalculator.Recalculate(await _state.Database.GetFuelEntriesAsync(vehicle.Id));
        await ShareTextFileAsync($"carpulse_fuel_{DateTime.Now:yyyyMMdd}.csv", CsvExportService.ExportFuelCsv(entries, _state.Settings), "Fuel Log CSV");
    }

    private async void OnExportExpenseCsvClicked(object? sender, EventArgs e)
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var entries = await _state.Database.GetExpensesAsync(vehicle.Id);
        await ShareTextFileAsync($"carpulse_service_{DateTime.Now:yyyyMMdd}.csv", CsvExportService.ExportExpensesCsv(entries, _state.Settings), "Service & Parts CSV");
    }

    private async void OnImportCsvClicked(object? sender, EventArgs e)
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select Car Pulse or compatible CSV file" });
            if (picked == null) return;

            await using var stream = await picked.OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var csv = await reader.ReadToEndAsync();

            var vehicle = await _state.EnsureActiveVehicleAsync();
            var result = CsvImportService.ImportCsv(
                csv, vehicle.Id, _state.Settings,
                await _state.Database.GetFuelEntriesAsync(vehicle.Id),
                await _state.Database.GetExpensesAsync(vehicle.Id));

            await _state.Database.SaveFuelEntriesBulkAsync(result.FuelEntries, vehicle.Id);
            await _state.Database.SaveExpensesBulkAsync(result.ExpenseEntries);

            _state.NotifyDataChanged();
            await DisplayAlertAsync(
                "CSV Import Complete",
                $"Format: {result.DetectedFormat}\nAdded: {result.FuelEntries.Count} fuel, {result.ExpenseEntries.Count} service/cost\nSkipped: {result.SkippedDuplicates} duplicates, {result.SkippedInvalidRows} invalid rows",
                "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Import Failed", ex.Message, "OK");
        }
    }

    private async void OnExportReportClicked(object? sender, EventArgs e)
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var html = HtmlReportService.GenerateVehicleReport(
            vehicle,
            await _state.Database.GetFuelEntriesAsync(vehicle.Id),
            await _state.Database.GetExpensesAsync(vehicle.Id),
            await _state.Database.GetRemindersAsync(vehicle.Id),
            _state.Settings,
            DateTime.UtcNow);
        await ShareTextFileAsync($"carpulse_report_{DateTime.Now:yyyyMMdd}.html", html, "Car Pulse Report (Print to PDF)");
    }

    public static async Task ShareTextFileAsync(string filename, string content, string title)
    {
        var path = Path.Combine(FileSystem.CacheDirectory, filename);
        await File.WriteAllTextAsync(path, content, Encoding.UTF8);
        await Share.Default.RequestAsync(new ShareFileRequest { Title = title, File = new ShareFile(path) });
    }
}
