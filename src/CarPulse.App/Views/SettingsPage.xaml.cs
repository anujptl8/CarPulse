using System.Globalization;
using System.Text;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(StartUpdate), "startUpdate")]
public partial class SettingsPage : ContentPage
{
    private static readonly (string Symbol, string Label)[] CurrencyOptions =
    [
        ("₹", "₹ INR"),
        ("$", "$ USD"),
        ("€", "€ EUR"),
        ("£", "£ GBP"),
        ("¥", "¥ JPY / CNY"),
        ("A$", "A$ AUD"),
        ("C$", "C$ CAD"),
        ("CHF", "CHF"),
        ("AED", "AED"),
        ("SAR", "SAR"),
        ("S$", "S$ SGD"),
        ("NZ$", "NZ$ NZD"),
        ("₩", "₩ KRW"),
        ("R$", "R$ BRL"),
        ("R", "R ZAR"),
        ("₺", "₺ TRY"),
        ("₱", "₱ PHP"),
        ("฿", "฿ THB"),
        ("Rp", "Rp IDR"),
        ("RM", "RM MYR"),
        ("₫", "₫ VND"),
        ("kr", "kr SEK / NOK"),
        ("zł", "zł PLN"),
        ("₽", "₽ RUB"),
        ("MX$", "MX$ MXN")
    ];

    private readonly AppStateService _state;
    private readonly AppUpdateCoordinator _updater;
    private bool _loadingPrefs;
    private bool _updateSubscribed;

    public string StartUpdate { get; set; } = string.Empty;

    public SettingsPage(AppStateService state, AppUpdateCoordinator updater)
    {
        InitializeComponent();
        _state = state;
        _updater = updater;
        CurrencyPicker.ItemsSource = CurrencyOptions.Select(c => c.Label).ToList();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_updateSubscribed)
        {
            _updateSubscribed = true;
            _updater.UpdateStateChanged += RefreshUpdateCard;
        }
        LoadPrefs();
        RefreshUpdateCard();

        if (StartUpdate == "1")
        {
            StartUpdate = string.Empty;
            await _updater.StartDownloadAndPromptAsync(this);
        }
        else
        {
            _ = _updater.CheckHourlyAsync();
        }
    }

    protected override void OnDisappearing()
    {
        if (_updateSubscribed)
        {
            _updateSubscribed = false;
            _updater.UpdateStateChanged -= RefreshUpdateCard;
        }
        base.OnDisappearing();
    }

    private void RefreshUpdateCard()
    {
        var update = _updater.AvailableUpdate;
        var currentVer = AppInfo.Current.VersionString;
        CurrentVersionLabel.Text = $"Current version: v{currentVer}";
        LastCheckedLabel.Text = FormatLastChecked(_updater.LastCheckedUtc);

        if (update == null || !AppUpdateChecker.IsNewerVersion(currentVer, update.LatestVersion))
        {
            UpdateCard.IsVisible = false;
            return;
        }

        UpdateCard.IsVisible = true;
        UpdateVersionBadge.Text = $"v{currentVer} → v{update.LatestVersion}";

        var notes = ChangelogParser.FormatReleaseNotes(update.ReleaseNotes, maxChars: 1400);
        UpdateNotesHeaderLabel.Text = $"What's new in v{update.LatestVersion}";
        UpdateNotesLabel.Text = string.IsNullOrWhiteSpace(notes)
            ? "No release notes included for this update."
            : notes;
        UpdateNotesBox.IsVisible = true;

        var isPostponed = AppUpdateChecker.IsPostponed(_updater.PostponedUntilUtc, DateTime.UtcNow);
        UpdatePostponeBtn.IsVisible = _updater.DownloadPhase == UpdateDownloadPhase.Idle && !isPostponed;

        switch (_updater.DownloadPhase)
        {
            case UpdateDownloadPhase.Downloading:
                UpdateStatusLabel.Text = string.IsNullOrWhiteSpace(_updater.StatusMessage) ? "Downloading update…" : _updater.StatusMessage;
                UpdateProgressBar.IsVisible = true;
                UpdateProgressBar.Progress = _updater.DownloadProgress;
                UpdateActionBtn.Text = "Cancel";
                UpdateActionBtn.IsEnabled = true;
                break;
            case UpdateDownloadPhase.Verifying:
                UpdateStatusLabel.Text = string.IsNullOrWhiteSpace(_updater.StatusMessage) ? "Verifying checksum…" : _updater.StatusMessage;
                UpdateProgressBar.IsVisible = true;
                UpdateProgressBar.Progress = 1;
                UpdateActionBtn.Text = "Verifying";
                UpdateActionBtn.IsEnabled = false;
                break;
            case UpdateDownloadPhase.ReadyToInstall:
                UpdateStatusLabel.Text = string.IsNullOrWhiteSpace(_updater.StatusMessage)
                    ? $"v{update.LatestVersion} ready to install."
                    : _updater.StatusMessage;
                UpdateProgressBar.IsVisible = false;
                UpdateActionBtn.Text = "Install Now";
                UpdateActionBtn.IsEnabled = true;
                break;
            case UpdateDownloadPhase.Failed:
                UpdateStatusLabel.Text = string.IsNullOrWhiteSpace(_updater.StatusMessage)
                    ? "Download failed. Tap to retry."
                    : _updater.StatusMessage;
                UpdateProgressBar.IsVisible = false;
                UpdateActionBtn.Text = "Retry";
                UpdateActionBtn.IsEnabled = true;
                break;
            default:
                var sizeText = update.AssetSizeBytes > 0 ? $" · {update.AssetSizeBytes / (1024.0 * 1024.0):0.0} MB" : string.Empty;
                var postponeNote = isPostponed ? " · Postponed" : string.Empty;
                UpdateStatusLabel.Text = $"Current v{currentVer} · Latest v{update.LatestVersion}{sizeText}{postponeNote}";
                UpdateProgressBar.IsVisible = false;
                UpdateActionBtn.Text = "Update Now";
                UpdateActionBtn.IsEnabled = true;
                break;
        }
    }

    private void OnPostponeUpdateClicked(object? sender, EventArgs e)
    {
        _updater.PostponeUpdate();
        RefreshUpdateCard();
    }

    private async void OnOpenChangelogClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ChangelogPage));

    private async void OnUpdateNowClicked(object? sender, EventArgs e)
    {
        if (_updater.DownloadPhase == UpdateDownloadPhase.Downloading)
        {
            _updater.CancelDownload();
            return;
        }
        await _updater.StartDownloadAndPromptAsync(this);
    }

    private async void OnCheckUpdatesClicked(object? sender, EventArgs e)
    {
        if (!CheckUpdatesBtn.IsEnabled) return;
        CheckUpdatesBtn.IsEnabled = false;
        CheckUpdatesBtn.Text = "Checking…";
        LastCheckedLabel.Text = "Checking GitHub for the latest version…";
        try
        {
            var result = await _updater.CheckForUpdatesAsync(force: true);
            RefreshUpdateCard();

            switch (result.Status)
            {
                case UpdateCheckStatus.UpdateAvailable when result.Update != null:
                    var notesPreview = ChangelogParser.FormatReleaseNotes(result.Update.ReleaseNotes, maxChars: 700);
                    var notesBlock = string.IsNullOrWhiteSpace(notesPreview) ? string.Empty : $"\n\nWhat's new:\n{notesPreview}";
                    var downloadNow = await DisplayAlertAsync(
                        "Update Available",
                        $"Current version: v{AppInfo.Current.VersionString}\nNew version: v{result.Update.LatestVersion}{notesBlock}\n\nDownload and install now?",
                        "Update Now",
                        "Postpone");
                    if (downloadNow)
                        await _updater.StartDownloadAndPromptAsync(this);
                    else
                        _updater.PostponeUpdate();
                    break;
                case UpdateCheckStatus.UpToDate:
                    await DisplayAlertAsync("Up to Date", result.Message, "OK");
                    break;
                case UpdateCheckStatus.Offline:
                    await DisplayAlertAsync("Offline", result.Message, "OK");
                    break;
                case UpdateCheckStatus.Failed:
                    await DisplayAlertAsync("Update Check Failed", result.Message, "OK");
                    break;
            }
        }
        finally
        {
            CheckUpdatesBtn.Text = "Check for Updates";
            CheckUpdatesBtn.IsEnabled = true;
            LastCheckedLabel.Text = FormatLastChecked(_updater.LastCheckedUtc);
        }
    }

    private static string FormatLastChecked(DateTime? lastUtc)
    {
        if (!lastUtc.HasValue) return "Last checked: not checked yet";
        var local = lastUtc.Value.ToLocalTime();
        var prefix = local.Date == DateTime.Today ? "Today" : local.ToString("dd MMM");
        return $"Last checked: {prefix}, {local:HH:mm}";
    }

    private void LoadPrefs()
    {
        _loadingPrefs = true;
        try
        {
            var s = _state.Settings;
            OwnerEntry.Text = s.OwnerName;
            var curIdx = Array.FindIndex(CurrencyOptions, c => string.Equals(c.Symbol, s.CurrencySymbol, StringComparison.OrdinalIgnoreCase));
            CurrencyPicker.SelectedIndex = curIdx >= 0 ? curIdx : 0;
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
                ? "Saves rotating JSON snapshots in Documents/CarPulse/backups/."
                : $"Last auto-backup: {s.LastAutoBackupText}";
            CompleteBackupStatusLabel.Text = string.IsNullOrWhiteSpace(s.LastCompleteBackupText)
                ? "Complete backup (.zip): not created yet"
                : $"Last complete (.zip): {s.LastCompleteBackupText}";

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
        s.CurrencySymbol = CurrencyPicker.SelectedIndex >= 0 && CurrencyPicker.SelectedIndex < CurrencyOptions.Length
            ? CurrencyOptions[CurrencyPicker.SelectedIndex].Symbol
            : "₹";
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

    private async void OnCompleteBackupNowClicked(object? sender, EventArgs e)
    {
        var btn = sender as Button;
        if (btn != null && !btn.IsEnabled) return;
        var origText = btn?.Text;
        if (btn != null) { btn.IsEnabled = false; btn.Text = "Creating backup…"; }
        try
        {
            var created = await _state.CreateCompleteBackupAsync();
            if (created == null)
            {
                await DisplayAlertAsync("Backup Failed", "Could not create the complete backup file.", "OK");
                return;
            }
            CompleteBackupStatusLabel.Text = $"Last complete (.zip): {_state.Settings.LastCompleteBackupText}";
            var share = await DisplayAlertAsync(
                "Complete Backup Saved",
                $"Saved {created.FileName} ({created.EmbeddedFiles} attached file(s) included).\n\nLocation: {created.DisplayLocation}",
                "Share Copy",
                "Done");
            if (share)
                await Share.Default.RequestAsync(new ShareFileRequest { Title = "Car Pulse Complete Backup", File = new ShareFile(created.LocalPath, created.MimeType) });
        }
        finally
        {
            if (btn != null) { btn.Text = origText ?? "Complete Backup Now (.zip)"; btn.IsEnabled = true; }
        }
    }

    private async void OnOpenBackupCenterClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(BackupRestorePage));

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
