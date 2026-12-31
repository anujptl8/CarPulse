using CarPulse.App.Data;
using CarPulse.Core.Services;

namespace CarPulse.App.Services;

public enum UpdateDownloadPhase
{
    Idle = 0,
    Downloading = 1,
    Verifying = 2,
    ReadyToInstall = 3,
    Failed = 4
}

public enum UpdateCheckStatus
{
    UpToDate = 0,
    UpdateAvailable = 1,
    Offline = 2,
    Failed = 3,
    Busy = 4
}

public sealed record UpdateCheckResult(UpdateCheckStatus Status, AvailableUpdate? Update, string Message);

public sealed class AppUpdateCoordinator
{
    private static readonly HttpClient CheckHttp = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly HttpClient DownloadHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    private readonly SettingsStore _settingsStore;
    private readonly AppStateService _state;
    private readonly SemaphoreSlim _checkLock = new(1, 1);

    private CancellationTokenSource? _downloadCts;
    private string _lastPromptedVersion = string.Empty;
    private DateTime _lastAttemptUtc = DateTime.MinValue;
    private DateTime _lastPromptedUtc = DateTime.MinValue;

    public AvailableUpdate? AvailableUpdate { get; private set; }
    public UpdateDownloadPhase DownloadPhase { get; private set; } = UpdateDownloadPhase.Idle;
    public double DownloadProgress { get; private set; }
    public string StatusMessage { get; private set; } = string.Empty;
    public string DownloadedApkPath { get; private set; } = string.Empty;
    public DateTime? LastCheckedUtc => _settingsStore.LoadUpdateLastCheckUtc();
    public DateTime? PostponedUntilUtc => _settingsStore.LoadUpdatePostponedUntilUtc();
    public bool ShouldShowBanner => AppUpdateChecker.ShouldShowBanner(AvailableUpdate, _settingsStore.LoadUpdatePostponedUntilUtc(), AppInfo.Current.VersionString, DateTime.UtcNow);

    public event Action? UpdateStateChanged;
    public event Action<string, int>? ToastRequested;

    private string UpdatesDirectory => Path.Combine(FileSystem.CacheDirectory, "updates");

    static AppUpdateCoordinator()
    {
        CheckHttp.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App");
        DownloadHttp.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App");
    }

    public AppUpdateCoordinator(SettingsStore settingsStore, AppStateService state)
    {
        _settingsStore = settingsStore;
        _state = state;
        LoadCachedState();
    }

    private void LoadCachedState()
    {
        // Clear legacy permanent postpone flag so upgrades honor the 2-day postpone timer.
        _settingsStore.ClearLegacyUpdatePopupPostponed();

        var currentVer = AppInfo.Current.VersionString;
        var cached = AppUpdateChecker.DeserializeUpdate(_settingsStore.LoadUpdateCachedJson());
        if (cached != null && AppUpdateChecker.IsNewerVersion(currentVer, cached.LatestVersion))
        {
            cached.CurrentVersion = currentVer;
            AvailableUpdate = cached;
        }
        else if (cached != null)
        {
            _settingsStore.SaveUpdateCachedJson(string.Empty);
            _settingsStore.SaveUpdatePostponedUntilUtc(null);
            CleanupDownloadedFiles();
        }

        var (savedPath, savedVer) = _settingsStore.LoadDownloadedUpdate();
        if (AvailableUpdate != null &&
            !string.IsNullOrWhiteSpace(savedPath) &&
            File.Exists(savedPath) &&
            string.Equals(savedVer, AvailableUpdate.LatestVersion, StringComparison.OrdinalIgnoreCase))
        {
            DownloadedApkPath = savedPath;
            DownloadPhase = UpdateDownloadPhase.ReadyToInstall;
            DownloadProgress = 1.0;
            StatusMessage = $"v{AvailableUpdate.LatestVersion} downloaded and ready to install.";
        }
        else if (!string.IsNullOrWhiteSpace(savedPath))
        {
            _settingsStore.SaveDownloadedUpdate(string.Empty, string.Empty);
            CleanupDownloadedFiles();
        }
    }

    public async Task<AvailableUpdate?> CheckHourlyAsync(bool force = false)
    {
        var result = await CheckForUpdatesAsync(force);
        return result.Update ?? AvailableUpdate;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool force = false)
    {
        if (!await _checkLock.WaitAsync(0))
            return new UpdateCheckResult(UpdateCheckStatus.Busy, AvailableUpdate, "Already checking for updates…");
        try
        {
            var currentVer = AppInfo.Current.VersionString;
            if (AvailableUpdate != null && !AppUpdateChecker.IsNewerVersion(currentVer, AvailableUpdate.LatestVersion))
            {
                AvailableUpdate = null;
                _settingsStore.SaveUpdateCachedJson(string.Empty);
                CleanupDownloadedFiles();
                ResetDownloadState();
                RaiseStateChanged();
            }

            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
                return new UpdateCheckResult(UpdateCheckStatus.Offline, AvailableUpdate, "No internet connection. Connect and try again.");

            // Tiny anti-bounce cooldown (15s) instead of waiting for the next clock hour;
            // ETag 304 responses do not consume GitHub's unauthenticated API rate limit.
            var nowAttempt = DateTime.UtcNow;
            if (!force && (nowAttempt - _lastAttemptUtc) < AppUpdateChecker.InstantCheckCooldown)
            {
                return AvailableUpdate != null
                    ? new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, AvailableUpdate, $"Update available: v{AvailableUpdate.LatestVersion}.")
                    : new UpdateCheckResult(UpdateCheckStatus.UpToDate, null, $"You're on the latest version (v{currentVer}).");
            }
            _lastAttemptUtc = nowAttempt;

            using var req = new HttpRequestMessage(HttpMethod.Get, AppUpdateChecker.LatestReleaseApiUrl);
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            var (savedEtag, savedAppVer) = _settingsStore.LoadUpdateETag();
            if (!force && !string.IsNullOrWhiteSpace(savedEtag) && string.Equals(savedAppVer, currentVer, StringComparison.OrdinalIgnoreCase))
                req.Headers.TryAddWithoutValidation("If-None-Match", savedEtag);

            using var resp = await CheckHttp.SendAsync(req);
            var nowUtc = DateTime.UtcNow;

            if (resp.StatusCode == System.Net.HttpStatusCode.NotModified)
            {
                _settingsStore.SaveUpdateLastCheckUtc(nowUtc);
                RaiseStateChanged();
                return AvailableUpdate != null
                    ? new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, AvailableUpdate, $"Update available: v{AvailableUpdate.LatestVersion}.")
                    : new UpdateCheckResult(UpdateCheckStatus.UpToDate, null, $"You're on the latest version (v{currentVer}).");
            }

            if (!resp.IsSuccessStatusCode)
            {
                var reason = (int)resp.StatusCode == 403
                    ? "GitHub rate limit reached. Try again later."
                    : $"Could not reach GitHub (HTTP {(int)resp.StatusCode}).";
                return new UpdateCheckResult(UpdateCheckStatus.Failed, AvailableUpdate, reason);
            }

            var json = await resp.Content.ReadAsStringAsync();
            var latest = AppUpdateChecker.FindLatestUpdateFromReleasesJson(json, currentVer, nowUtc);
            var etag = resp.Headers.ETag?.Tag ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(etag))
                _settingsStore.SaveUpdateETag(etag, currentVer);
            _settingsStore.SaveUpdateLastCheckUtc(nowUtc);

            if (latest != null)
            {
                var versionChanged = AvailableUpdate == null ||
                                     !string.Equals(AvailableUpdate.LatestVersion, latest.LatestVersion, StringComparison.OrdinalIgnoreCase);
                AvailableUpdate = latest;
                _settingsStore.SaveUpdateCachedJson(AppUpdateChecker.SerializeUpdate(latest));
                if (versionChanged && !string.Equals(_settingsStore.LoadDownloadedUpdate().Version, latest.LatestVersion, StringComparison.OrdinalIgnoreCase))
                {
                    CleanupDownloadedFiles();
                    ResetDownloadState();
                }
                RaiseStateChanged();
                return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, AvailableUpdate, $"Update available: v{latest.LatestVersion}.");
            }

            AvailableUpdate = null;
            _settingsStore.SaveUpdateCachedJson(string.Empty);
            _settingsStore.SaveUpdatePostponedUntilUtc(null);
            CleanupDownloadedFiles();
            ResetDownloadState();
            RaiseStateChanged();
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, null, $"You're on the latest version (v{currentVer}).");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, AvailableUpdate, $"Check failed: {ex.Message}");
        }
        finally
        {
            _checkLock.Release();
        }
    }

    public void PostponeUpdate()
    {
        _settingsStore.SaveUpdatePostponedUntilUtc(DateTime.UtcNow + AppUpdateChecker.PostponeDuration);
        _lastPromptedVersion = string.Empty;
        _lastPromptedUtc = DateTime.MinValue;
        RaiseStateChanged();
        MainThread.BeginInvokeOnMainThread(() =>
            ToastRequested?.Invoke("You can update later in Settings.", 5000));
    }

    public async Task MaybeShowPopupAsync(Page hostPage, bool force = false)
    {
        if (App.IsLocked) return;

        var update = await CheckHourlyAsync(force);
        if (App.IsLocked) return;

        var currentVer = AppInfo.Current.VersionString;
        var nowUtc = DateTime.UtcNow;
        if (!AppUpdateChecker.ShouldShowPopup(update, _settingsStore.LoadUpdatePostponedUntilUtc(), currentVer, nowUtc))
            return;

        if (string.Equals(_lastPromptedVersion, update!.LatestVersion, StringComparison.OrdinalIgnoreCase) &&
            (nowUtc - _lastPromptedUtc) < AppUpdateChecker.PostponeDuration)
            return;

        _lastPromptedVersion = update.LatestVersion;
        _lastPromptedUtc = nowUtc;
        var notes = ChangelogParser.FormatReleaseNotes(update.ReleaseNotes, maxChars: 600);
        var notesSection = string.IsNullOrWhiteSpace(notes) ? string.Empty : $"\n\nWhat's new:\n{notes}";
        var doUpdate = await hostPage.DisplayAlertAsync(
            "Update Available",
            $"An update is available.\n\nCurrent version: v{currentVer}\nNew version: v{update.LatestVersion}{notesSection}\n\nPostponing hides this notice for 2 days.",
            "Update",
            "Postpone");

        if (doUpdate)
        {
            if (Shell.Current != null)
                await Shell.Current.GoToAsync($"{nameof(Views.SettingsPage)}?startUpdate=1");
        }
        else
        {
            PostponeUpdate();
        }
    }

    public void CancelDownload()
    {
        try { _downloadCts?.Cancel(); } catch { }
    }

    public async Task StartDownloadAndPromptAsync(Page hostPage)
    {
        var update = AvailableUpdate;
        if (update == null) return;

        if (DownloadPhase == UpdateDownloadPhase.ReadyToInstall &&
            !string.IsNullOrWhiteSpace(DownloadedApkPath) &&
            File.Exists(DownloadedApkPath))
        {
            await PromptAndInstallAsync(hostPage, DownloadedApkPath, update.LatestVersion);
            return;
        }

        if (DownloadPhase is UpdateDownloadPhase.Downloading or UpdateDownloadPhase.Verifying)
            return;

        if (!AppUpdateChecker.IsTrustedDownloadUrl(update.DownloadUrl))
        {
            SetFailure("Download URL is not trusted.");
            return;
        }

        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        {
            await hostPage.DisplayAlertAsync("Offline", "Connect to the internet to download the update.", "OK");
            return;
        }

        var cts = new CancellationTokenSource();
        _downloadCts = cts;
        var destPath = string.Empty;

        try
        {
            Directory.CreateDirectory(UpdatesDirectory);
            CleanupDownloadedFiles();
            destPath = Path.Combine(UpdatesDirectory, AppUpdateChecker.SanitizeAssetFileName(update.AssetName));

            DownloadPhase = UpdateDownloadPhase.Downloading;
            DownloadProgress = 0;
            StatusMessage = "Starting download...";
            RaiseStateChanged();

            using var resp = await DownloadHttp.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            resp.EnsureSuccessStatusCode();
            if (resp.RequestMessage?.RequestUri != null &&
                !AppUpdateChecker.IsTrustedDownloadUrl(resp.RequestMessage.RequestUri.ToString()))
                throw new InvalidDataException("Download redirected to an untrusted host.");

            var totalBytes = resp.Content.Headers.ContentLength ?? update.AssetSizeBytes;
            await using (var remote = await resp.Content.ReadAsStreamAsync(cts.Token))
            await using (var local = File.Create(destPath))
            {
                var buffer = new byte[65536];
                long readTotal = 0;
                var lastUiUpdate = Environment.TickCount64;

                while (true)
                {
                    var read = await remote.ReadAsync(buffer, cts.Token);
                    if (read == 0) break;
                    await local.WriteAsync(buffer.AsMemory(0, read), cts.Token);
                    readTotal += read;

                    var nowTick = Environment.TickCount64;
                    if (nowTick - lastUiUpdate >= 100 || (totalBytes > 0 && readTotal == totalBytes))
                    {
                        lastUiUpdate = nowTick;
                        DownloadProgress = totalBytes > 0 ? Math.Clamp((double)readTotal / totalBytes, 0, 1) : 0;
                        StatusMessage = totalBytes > 0
                            ? $"Downloading… {DownloadProgress * 100:0}% ({FormatMb(readTotal)} / {FormatMb(totalBytes)} MB)"
                            : $"Downloading… {FormatMb(readTotal)} MB";
                        RaiseStateChanged();
                    }
                }
            }

            if (!IsValidApkHeader(destPath))
                throw new InvalidDataException("Downloaded file is not a valid APK package.");

            if (!string.IsNullOrWhiteSpace(update.Sha256Url) && AppUpdateChecker.IsTrustedDownloadUrl(update.Sha256Url))
            {
                DownloadPhase = UpdateDownloadPhase.Verifying;
                DownloadProgress = 1;
                StatusMessage = "Verifying download integrity…";
                RaiseStateChanged();

                var shaText = await CheckHttp.GetStringAsync(update.Sha256Url, cts.Token);
                var expected = AppUpdateChecker.ParseExpectedSha256(shaText);
                if (expected != null)
                {
                    var actual = AppUpdateChecker.ComputeFileSha256(destPath);
                    if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Downloaded APK checksum did not match the release checksum.");
                }
            }

            DownloadedApkPath = destPath;
            _settingsStore.SaveDownloadedUpdate(destPath, update.LatestVersion);
            DownloadPhase = UpdateDownloadPhase.ReadyToInstall;
            DownloadProgress = 1;
            StatusMessage = $"v{update.LatestVersion} ready to install.";
            RaiseStateChanged();

            await PromptAndInstallAsync(hostPage, destPath, update.LatestVersion);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(destPath);
            ResetDownloadState();
            StatusMessage = "Download cancelled.";
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            TryDeleteFile(destPath);
            SetFailure($"In-app download failed: {ex.Message}");

            var usePhoneDownloader = await hostPage.DisplayAlertAsync(
                "Download Failed",
                $"Could not finish downloading inside the app.\n\nUse your phone's downloader instead?",
                "Use Phone Downloader",
                "Cancel");

            if (usePhoneDownloader)
                FallbackToSystemDownloader(hostPage, update);
        }
        finally
        {
            if (ReferenceEquals(_downloadCts, cts))
                _downloadCts = null;
            cts.Dispose();
        }
    }

    public void FallbackToSystemDownloader(Page hostPage, AvailableUpdate update)
    {
        var (enqueued, err) = Platforms.Android.ApkUpdaterService.EnqueueSystemDownload(
            Platform.AppContext, update.DownloadUrl, update.AssetName, update.LatestVersion);

        if (enqueued)
        {
            StatusMessage = "Downloading with phone downloader… Check your Downloads notification when done.";
            RaiseStateChanged();
        }
        else
        {
            StatusMessage = $"System downloader unavailable: {err}";
            RaiseStateChanged();
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try { await Launcher.Default.OpenAsync(update.DownloadUrl); } catch { }
            });
        }
    }

    private static async Task PromptAndInstallAsync(Page hostPage, string apkPath, string latestVersion)
    {
        var install = await hostPage.DisplayAlertAsync(
            "Download Complete",
            $"Car Pulse v{latestVersion} has finished downloading.\n\nDo you want to update now?",
            "Update Now",
            "Later");

        if (!install) return;

        var (started, needsPerm, err) = Platforms.Android.ApkUpdaterService.LaunchApkInstaller(Platform.AppContext, apkPath);
        if (needsPerm)
        {
            var openSettings = await hostPage.DisplayAlertAsync(
                "Install Permission Needed",
                err,
                "Open Settings",
                "Cancel");
            if (openSettings)
                Platforms.Android.ApkUpdaterService.OpenUnknownSourcesSettings(Platform.AppContext);
        }
        else if (!started)
        {
            await hostPage.DisplayAlertAsync("Install Failed", err, "OK");
        }
    }

    private void SetFailure(string msg)
    {
        DownloadPhase = UpdateDownloadPhase.Failed;
        DownloadProgress = 0;
        StatusMessage = msg;
        RaiseStateChanged();
    }

    private void ResetDownloadState()
    {
        DownloadPhase = UpdateDownloadPhase.Idle;
        DownloadProgress = 0;
        DownloadedApkPath = string.Empty;
        StatusMessage = string.Empty;
    }

    private void CleanupDownloadedFiles()
    {
        try
        {
            if (Directory.Exists(UpdatesDirectory))
            {
                foreach (var f in Directory.GetFiles(UpdatesDirectory, "*.apk"))
                    TryDeleteFile(f);
            }
        }
        catch { }
        _settingsStore.SaveDownloadedUpdate(string.Empty, string.Empty);
        DownloadedApkPath = string.Empty;
    }

    private static void TryDeleteFile(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    private static bool IsValidApkHeader(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 4) return false;
            Span<byte> magic = stackalloc byte[4];
            using var fs = File.OpenRead(path);
            return fs.Read(magic) == 4 && magic[0] == 0x50 && magic[1] == 0x4B && magic[2] == 0x03 && magic[3] == 0x04;
        }
        catch
        {
            return false;
        }
    }

    private static string FormatMb(long bytes) => $"{bytes / (1024.0 * 1024.0):0.0}";

    private void RaiseStateChanged() => MainThread.BeginInvokeOnMainThread(() => UpdateStateChanged?.Invoke());
}
