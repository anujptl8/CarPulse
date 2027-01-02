using System.Text;
using CarPulse.App.Services;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(StartUpdate), "startUpdate")]
public partial class SettingsPage : ContentPage
{
    private readonly AppStateService _state;
    private readonly AppUpdateCoordinator _updater;
    private bool _updateSubscribed;

    public string StartUpdate { get; set; } = string.Empty;

    public SettingsPage(AppStateService state, AppUpdateCoordinator updater)
    {
        InitializeComponent();
        _state = state;
        _updater = updater;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_updateSubscribed)
        {
            _updateSubscribed = true;
            _updater.UpdateStateChanged += RefreshUpdateCard;
        }
        RefreshSummaries();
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

    private void RefreshSummaries()
    {
        var s = _state.Settings;
        GeneralSummaryLabel.Text =
            $"{s.CurrencySymbol} · {UnitConverter.DistanceLabel(s.DistanceUnit)} · {UnitConverter.VolumeLabel(s.VolumeUnit)} · {UnitConverter.EfficiencyLabel(s.EfficiencyUnit)} · {s.ThemeMode}";

        TripSummaryLabel.Text = s.TripAutoClubEnabled
            ? $"Auto-club ON ({s.TripClubMaxLegKm:0.#} km / {s.TripClubMaxGapMinutes}m) · BT wake & places"
            : "Auto-start, BT wake, saved places & privacy zones";

        var leadKm = UnitConverter.FromKm(s.ReminderDueSoonKm, s.DistanceUnit);
        AlertsSummaryLabel.Text =
            $"{s.ReminderDueSoonDays}d / {leadKm:0} {UnitConverter.DistanceLabel(s.DistanceUnit)} lead · {(s.NotificationsEnabled ? "Alerts ON" : "Alerts OFF")} · {(s.AppLockEnabled ? "Lock ON" : "Lock OFF")}";

        BackupSummaryLabel.Text = s.AutoBackupEnabled
            ? (string.IsNullOrWhiteSpace(s.LastCompleteBackupText)
                ? "Auto-backup ON · Complete (.zip) & separate backups"
                : $"Auto ON · Last .zip: {s.LastCompleteBackupText.Split('·')[0].Trim()}")
            : "Auto-backup OFF · Complete (.zip) & separate backups";

        var androidVer = global::Android.OS.Build.VERSION.Release ?? "16";
        var sdk = (int)global::Android.OS.Build.VERSION.SdkInt;
        var abi = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant() == "arm64"
            ? "arm64-v8a"
            : System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        AboutLabel.Text = $"Car Pulse v{AppInfo.Current.VersionString} · Developed by Blue\nAndroid {androidVer} (API {sdk}) · {abi}";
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

    private async void OnGeneralTapped(object? sender, TappedEventArgs e) =>
        await Shell.Current.GoToAsync(nameof(GeneralSettingsPage));

    private async void OnTripSettingsTapped(object? sender, TappedEventArgs e) =>
        await Shell.Current.GoToAsync(nameof(TripSettingsPage));

    private async void OnAlertsSecurityTapped(object? sender, TappedEventArgs e) =>
        await Shell.Current.GoToAsync(nameof(AlertsSecuritySettingsPage));

    private async void OnBackupRestoreTapped(object? sender, TappedEventArgs e) =>
        await Shell.Current.GoToAsync(nameof(BackupRestorePage));

    private async void OnExportsReportsTapped(object? sender, TappedEventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ExportsReportsSettingsPage));

    private async void OnUpdateNowClicked(object? sender, EventArgs e)
    {
        if (_updater.DownloadPhase == UpdateDownloadPhase.Downloading)
        {
            _updater.CancelDownload();
            return;
        }
        await _updater.StartDownloadAndPromptAsync(this);
    }

    private void OnPostponeUpdateClicked(object? sender, EventArgs e)
    {
        _updater.PostponeUpdate();
        RefreshUpdateCard();
    }

    private async void OnOpenChangelogClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ChangelogPage));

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

    public static async Task ShareTextFileAsync(string filename, string content, string title)
    {
        var path = Path.Combine(FileSystem.CacheDirectory, filename);
        await File.WriteAllTextAsync(path, content, Encoding.UTF8);
        await Share.Default.RequestAsync(new ShareFileRequest { Title = title, File = new ShareFile(path) });
    }
}
