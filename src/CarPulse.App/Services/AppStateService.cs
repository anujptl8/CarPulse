using CarPulse.App.Data;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Services;

public sealed class AppStateService
{
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly SemaphoreSlim _backupLock = new(1, 1);
    private readonly object _syncStateLock = new();
    private readonly object _backupCtsLock = new();
    private bool _syncPending;
    private bool _syncForceNotification;
    private CancellationTokenSource? _backupDebounceCts;

    public CarPulseDatabase Database { get; }
    public SettingsStore SettingsStore { get; }
    public AttachmentStore Attachments { get; }

    public AppSettings Settings { get; private set; }
    public Vehicle? ActiveVehicle { get; private set; }

    public event Action? DataChanged;

    public AppStateService(
        CarPulseDatabase database,
        SettingsStore settingsStore,
        AttachmentStore attachments)
    {
        Database = database;
        SettingsStore = settingsStore;
        Attachments = attachments;
        Settings = settingsStore.Load();
    }

    public async Task<Vehicle> EnsureActiveVehicleAsync()
    {
        var vehicles = await Database.GetVehiclesAsync();
        if (vehicles.Count == 0)
        {
            var created = new Vehicle { Name = "My Car", PrimaryFuelType = FuelType.Petrol, ColorHex = "#0D9488" };
            await Database.SaveVehicleAsync(created);
            vehicles = [created];
        }

        ActiveVehicle = vehicles.FirstOrDefault(v => v.Id == Settings.ActiveVehicleId) ?? vehicles[0];
        if (Settings.ActiveVehicleId != ActiveVehicle.Id)
        {
            Settings.ActiveVehicleId = ActiveVehicle.Id;
            SettingsStore.Save(Settings);
        }
        return ActiveVehicle;
    }

    public void SetActiveVehicle(Vehicle vehicle)
    {
        ActiveVehicle = vehicle;
        Settings.ActiveVehicleId = vehicle.Id;
        SettingsStore.Save(Settings);
        NotifyDataChanged(dataMutated: false);
    }

    public void SaveSettings(AppSettings updated, bool scheduleNotifications = true, bool triggerSync = true, bool triggerAutoBackup = false)
    {
        Settings = updated;
        SettingsStore.Save(updated);
        ApplyTheme(updated.ThemeMode);
        if (scheduleNotifications)
            Platforms.Android.LocalNotificationService.ScheduleDailyCheck(Platform.AppContext, updated.NotificationsEnabled);
        DataChanged?.Invoke();
        if (triggerSync)
            _ = SyncWidgetAndRemindersAsync();
        if (triggerAutoBackup && Settings.AutoBackupEnabled)
            ScheduleAutoBackup();
    }

    public static void ApplyTheme(AppThemeMode mode)
    {
        if (Application.Current == null) return;
        Application.Current.UserAppTheme = mode switch
        {
            AppThemeMode.Light => AppTheme.Light,
            AppThemeMode.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };
    }

    public async Task SyncWidgetAndRemindersAsync(bool forceNotification = false)
    {
        lock (_syncStateLock)
        {
            _syncPending = true;
            if (forceNotification) _syncForceNotification = true;
        }

        if (!await _syncLock.WaitAsync(0)) return;
        try
        {
            while (true)
            {
                bool force;
                lock (_syncStateLock)
                {
                    if (!_syncPending) break;
                    _syncPending = false;
                    force = _syncForceNotification;
                    _syncForceNotification = false;
                }

                await RunSyncOnceAsync(force);
            }
        }
        catch
        {
            // Never disrupt app UI if widget/notification sync fails
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task RunSyncOnceAsync(bool forceNotification)
    {
        var vehicle = await EnsureActiveVehicleAsync();
        var fuel = await Database.GetFuelEntriesAsync(vehicle.Id);
        var expenses = await Database.GetExpensesAsync(vehicle.Id);
        var trips = await Database.GetTripsAsync(vehicle.Id);
        var summary = DashboardAggregator.Build(vehicle, fuel, expenses, DashboardPeriod.AllTime, DateTime.UtcNow, trips);

        string effText;
        if (vehicle.IsBiFuel)
        {
            var t1 = DashboardAggregator.Build(vehicle, fuel.Where(f => f.TankNumber != 2), [], DashboardPeriod.AllTime, DateTime.UtcNow);
            var t1Eff = t1.LatestKmPerLiter ?? t1.WeightedAvgKmPerLiter;
            effText = t1Eff.HasValue
                ? UnitConverter.FormatEfficiency(t1Eff, Settings.EfficiencyUnit, Settings.ShowThreeDecimals)
                : "Bi-fuel";
        }
        else
        {
            var effValue = summary.LatestKmPerLiter ?? summary.WeightedAvgKmPerLiter;
            effText = summary.IsEstimatedAverage && effValue.HasValue
                ? $"~ {UnitConverter.FormatEfficiency(effValue, Settings.EfficiencyUnit, Settings.ShowThreeDecimals)}"
                : UnitConverter.FormatEfficiency(effValue, Settings.EfficiencyUnit, Settings.ShowThreeDecimals);
        }

        var dLabel = UnitConverter.DistanceLabel(Settings.DistanceUnit);
        var subText = summary.LatestOdometerKm.HasValue
            ? $"Odo {UnitConverter.FromKm(summary.LatestOdometerKm.Value, Settings.DistanceUnit):N0} {dLabel}"
            : "Tap + Refuel to log";

        Platforms.Android.CarPulseWidgetProvider.RefreshAll(Platform.AppContext, vehicle.Name, effText, subText);

        var allVehicles = await Database.GetVehiclesAsync();
        var multiVehicle = allVehicles.Count > 1;
        var nowUtc = DateTime.UtcNow;
        var urgent = new List<(string Label, EvaluatedReminder Eval)>();
        foreach (var v in allVehicles)
        {
            var rems = await Database.GetRemindersAsync(v.Id);
            if (rems.Count == 0) continue;
            double odo;
            double? avgDailyKm;
            if (v.Id == vehicle.Id)
            {
                odo = summary.LatestOdometerKm ?? v.InitialOdometerKm;
                avgDailyKm = summary.AvgDailyKm;
            }
            else
            {
                odo = await Database.GetLatestOdometerKmAsync(v);
                var vf = await Database.GetFuelEntriesAsync(v.Id);
                var ve = await Database.GetExpensesAsync(v.Id);
                var vt = await Database.GetTripsAsync(v.Id);
                avgDailyKm = ReminderEvaluator.ComputeAverageDailyKm(vf, ve, vt, nowUtc);
            }
            foreach (var eval in ReminderEvaluator.EvaluateAll(
                rems, odo, nowUtc, Settings.DistanceUnit, Settings.ReminderDueSoonKm, Settings.ReminderDueSoonDays, avgDailyKm))
            {
                if (eval.Status == ReminderStatus.Ok) continue;
                var label = multiVehicle ? $"{v.Name}: {eval.Reminder.Title}" : eval.Reminder.Title;
                urgent.Add((label, eval));
            }
        }

        if (urgent.Count > 0)
        {
            var ordered = urgent
                .OrderByDescending(u => u.Eval.Status)
                .ThenByDescending(u => u.Eval.EffectiveProgress)
                .ThenBy(u => u.Eval.EffectiveDueDateUtc ?? DateTime.MaxValue)
                .ToList();
            var body = string.Join(" · ", ordered.Take(3).Select(u => $"{u.Label} ({u.Eval.StatusText})"));
            var digest = string.Join("|", ordered.Select(u => $"{u.Eval.Reminder.Id}:{u.Eval.Status}"));
            Platforms.Android.LocalNotificationService.SaveSnapshotAndMaybeNotify(
                Platform.AppContext, Settings.NotificationsEnabled, ordered.Count, body, digest, forceNotification);
        }
        else
        {
            Platforms.Android.LocalNotificationService.SaveSnapshotAndMaybeNotify(
                Platform.AppContext, Settings.NotificationsEnabled, 0, string.Empty, string.Empty, false);
        }
    }

    public async Task SyncBluetoothWatchListAsync()
    {
#if ANDROID
        try
        {
            var all = await Database.GetVehiclesAsync();
            Platforms.Android.AutoStartPreferences.SaveWatchedVehicles(all);
            Platforms.Android.CompanionDeviceHelper.StartObservingAllWatched(Platform.AppContext);
        }
        catch { }
#else
        await Task.CompletedTask;
#endif
    }

    public void NotifyDataChanged(bool dataMutated = true)
    {
        DataChanged?.Invoke();
        _ = SyncBluetoothWatchListAsync();
        _ = SyncWidgetAndRemindersAsync();
        if (dataMutated && Settings.AutoBackupEnabled)
            ScheduleAutoBackup();
    }

    private void ScheduleAutoBackup()
    {
        CancellationTokenSource cts;
        lock (_backupCtsLock)
        {
            _backupDebounceCts?.Cancel();
            cts = new CancellationTokenSource();
            _backupDebounceCts = cts;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000, cts.Token);
                await TriggerAutoBackupAsync();
            }
            catch (OperationCanceledException) { }
            finally
            {
                lock (_backupCtsLock)
                {
                    if (ReferenceEquals(_backupDebounceCts, cts))
                        _backupDebounceCts = null;
                }
                cts.Dispose();
            }
        });
    }

    public async Task<string> TriggerAutoBackupAsync()
    {
        await _backupLock.WaitAsync();
        try
        {
            var backup = await Database.ExportBackupAsync(Settings, AppInfo.Current.VersionString);
            var json = BackupService.Serialize(backup);
            var (ok, loc) = Platforms.Android.AutoBackupService.WriteBackup(Platform.AppContext, json);
            if (ok)
            {
                var text = $"{DateTime.Now:dd MMM HH:mm} · {loc}";
                Settings.LastAutoBackupText = text;
                SettingsStore.SaveLastAutoBackup(text);
                return loc;
            }
        }
        catch { }
        finally
        {
            _backupLock.Release();
        }
        return string.Empty;
    }

    public sealed record CreatedBackupInfo(
        string FileName,
        string DisplayLocation,
        string LocalPath,
        string MimeType,
        bool IsZip,
        int EmbeddedFiles,
        int MissingFiles);

    public async Task<CreatedBackupInfo?> CreateCompleteBackupAsync()
    {
        await _backupLock.WaitAsync();
        try
        {
            var appVer = AppInfo.Current.VersionString;
            var backup = await Database.ExportBackupAsync(Settings, appVer);
            var fileName = BackupService.BuildBackupFileName("complete", DateTime.Now, asZip: true);
            BackupWriteResult writeRes = new();

            var (ok, displayLoc, localPath) = Platforms.Android.AutoBackupService.WriteNamedBackup(
                Platform.AppContext,
                fileName,
                "application/zip",
                stream => { writeRes = BackupArchiveService.WriteZipArchive(stream, backup, Attachments.IsManagedFile); },
                prunePrefix: "carpulse_complete_",
                pruneExt: ".zip",
                maxRetained: Platforms.Android.AutoBackupService.MaxRetainedCompleteBackups);

            if (!ok) return null;

            var text = $"{DateTime.Now:dd MMM HH:mm} · {fileName}";
            Settings.LastCompleteBackupText = text;
            SettingsStore.SaveLastCompleteBackup(text);

            return new CreatedBackupInfo(
                fileName,
                displayLoc,
                localPath,
                "application/zip",
                IsZip: true,
                EmbeddedFiles: writeRes.EmbeddedFileCount,
                MissingFiles: writeRes.MissingFileCount);
        }
        catch
        {
            return null;
        }
        finally
        {
            _backupLock.Release();
        }
    }

    public async Task<CreatedBackupInfo?> CreateSectionBackupAsync(BackupSection section, bool activeVehicleOnly)
    {
        await _backupLock.WaitAsync();
        try
        {
            var info = BackupSectionCatalog.Get(section);
            Vehicle? filterVehicle = null;
            if (activeVehicleOnly && info.SupportsVehicleScope)
                filterVehicle = await EnsureActiveVehicleAsync();

            var appVer = AppInfo.Current.VersionString;
            var scoped = await Database.ExportScopedBackupAsync(
                Settings,
                section,
                filterVehicle?.Id,
                filterVehicle?.Name,
                appVer);

            var existingFileCount = info.MayIncludeFiles
                ? BackupArchiveService.CountExistingLocalFiles(scoped, Attachments.IsManagedFile)
                : 0;
            var asZip = existingFileCount > 0;
            var fileName = BackupService.BuildBackupFileName(info.Key, DateTime.Now, asZip, filterVehicle?.Name);
            var mime = asZip ? "application/zip" : "application/json";
            BackupWriteResult writeRes = new();

            var (ok, displayLoc, localPath) = Platforms.Android.AutoBackupService.WriteNamedBackup(
                Platform.AppContext,
                fileName,
                mime,
                stream =>
                {
                    if (asZip)
                    {
                        writeRes = BackupArchiveService.WriteZipArchive(stream, scoped, Attachments.IsManagedFile);
                    }
                    else
                    {
                        var bytes = System.Text.Encoding.UTF8.GetBytes(BackupService.Serialize(scoped));
                        stream.Write(bytes, 0, bytes.Length);
                    }
                },
                prunePrefix: $"carpulse_{info.Key}_",
                pruneExt: asZip ? ".zip" : ".json",
                maxRetained: Platforms.Android.AutoBackupService.MaxRetainedSectionBackups);

            if (!ok) return null;
            return new CreatedBackupInfo(
                fileName,
                displayLoc,
                localPath,
                mime,
                IsZip: asZip,
                EmbeddedFiles: writeRes.EmbeddedFileCount,
                MissingFiles: writeRes.MissingFileCount);
        }
        catch
        {
            return null;
        }
        finally
        {
            _backupLock.Release();
        }
    }

    public async Task<CarPulseDatabase.BackupRestoreSummary> RestoreFromStreamAsync(
        Stream backupStream,
        BackupInspection inspection,
        IReadOnlyCollection<BackupSection> selectedSections,
        BackupRestoreMode mode,
        string? fallbackVehicleId = null)
    {
        await _backupLock.WaitAsync();
        try
        {
            // Always take an automatic safety snapshot before touching the database.
            try
            {
                var pre = await Database.ExportBackupAsync(Settings, AppInfo.Current.VersionString);
                Platforms.Android.AutoBackupService.WriteSafetySnapshot(Platform.AppContext, BackupService.Serialize(pre));
            }
            catch { }

            Dictionary<string, string>? tokenMap = null;
            if (inspection.IsZip && backupStream.CanSeek)
            {
                tokenMap = BackupArchiveService.ExtractFilesForSections(
                    backupStream,
                    inspection.Backup,
                    selectedSections,
                    Attachments.AttachmentsDirectory,
                    Attachments.VaultDirectory);
            }

            var summary = await Database.RestoreSectionsAsync(
                inspection.Backup,
                selectedSections,
                mode,
                fallbackVehicleId,
                p => BackupArchiveService.ResolveRestoredPath(p, tokenMap) ?? string.Empty);
            summary.ExtractedFiles = tokenMap?.Count ?? 0;

            if (selectedSections.Contains(BackupSection.Settings) && inspection.Backup.Settings != null)
            {
                var restored = inspection.Backup.Settings;
                restored.LastAutoBackupText = Settings.LastAutoBackupText;
                restored.LastCompleteBackupText = Settings.LastCompleteBackupText;
                SaveSettings(restored, scheduleNotifications: true, triggerSync: false, triggerAutoBackup: false);
            }

            await EnsureActiveVehicleAsync();
            NotifyDataChanged(dataMutated: false);
            return summary;
        }
        finally
        {
            _backupLock.Release();
        }
    }
}
