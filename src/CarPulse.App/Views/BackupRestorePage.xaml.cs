using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class BackupRestorePage : ContentPage
{
    private readonly AppStateService _state;
    private bool _activeVehicleOnly;
    private bool _loadingSwitch;
    private bool _busy;
    private Vehicle? _activeVehicle;
    private List<Vehicle> _allVehicles = [];

    // Pending restore modal state
    private string? _pendingTempFilePath;
    private BackupInspection? _pendingInspection;
    private Platforms.Android.LocalBackupFile? _pendingLocalFile;
    private readonly Dictionary<BackupSection, CheckBox> _restoreCheckBoxes = [];
    private List<(BackupRestoreMode Mode, string Label, string Hint)> _restoreModes = [];

    public BackupRestorePage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshAllAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        if (RestoreOverlay.IsVisible)
        {
            RestoreOverlay.IsVisible = false;
            CleanupPendingRestore();
            return true;
        }
        return base.OnBackButtonPressed();
    }

    protected override void OnDisappearing()
    {
        CleanupPendingRestore();
        base.OnDisappearing();
    }

    private async Task RefreshAllAsync()
    {
        _loadingSwitch = true;
        try
        {
            AutoBackupSwitch.IsToggled = _state.Settings.AutoBackupEnabled;
        }
        finally
        {
            _loadingSwitch = false;
        }

        _activeVehicle = await _state.EnsureActiveVehicleAsync();
        _allVehicles = await _state.Database.GetVehiclesAsync(includeArchived: true);

        ScopeActiveBtn.Text = _activeVehicle.Name;
        UpdateScopeButtons();

        LastCompleteLabel.Text = string.IsNullOrWhiteSpace(_state.Settings.LastCompleteBackupText)
            ? "Not yet"
            : _state.Settings.LastCompleteBackupText.Split('·')[0].Trim();
        LastAutoLabel.Text = string.IsNullOrWhiteSpace(_state.Settings.LastAutoBackupText)
            ? "Not yet"
            : _state.Settings.LastAutoBackupText.Split('·')[0].Trim();

        var allCounts = await _state.Database.GetBackupSummaryCountsAsync();
        var refFiles = await CountLocalReferencedFilesAsync();
        SummaryLabel.Text =
            $"{_allVehicles.Count} vehicle(s) · {allCounts[BackupSection.Refuels]} refuels · {allCounts[BackupSection.Trips]} trips · {refFiles} file(s)";

        var displayCounts = _activeVehicleOnly
            ? await _state.Database.GetBackupSummaryCountsAsync(_activeVehicle.Id)
            : allCounts;

        BuildSectionRows(displayCounts);
        BuildLocalBackupRows();
    }

    private async Task<int> CountLocalReferencedFilesAsync()
    {
        try
        {
            var full = await _state.Database.ExportBackupAsync(_state.Settings, AppInfo.Current.VersionString);
            return BackupArchiveService.CountExistingLocalFiles(full, _state.Attachments.IsManagedFile);
        }
        catch
        {
            return 0;
        }
    }

    private void UpdateScopeButtons()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        void StylePill(Button btn, bool active)
        {
            if (active)
            {
                btn.BackgroundColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
                btn.TextColor = isDark ? Color.FromArgb("#041E1D") : Colors.White;
                btn.BorderColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
                btn.BorderWidth = 1;
            }
            else
            {
                btn.BackgroundColor = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#DCE6F4");
                btn.TextColor = isDark ? Colors.White : Color.FromArgb("#0B1324");
                btn.BorderColor = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
                btn.BorderWidth = 1;
            }
        }
        StylePill(ScopeAllBtn, !_activeVehicleOnly);
        StylePill(ScopeActiveBtn, _activeVehicleOnly);
    }

    private void BuildSectionRows(Dictionary<BackupSection, int> counts)
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        SectionsStack.Children.Clear();

        foreach (var info in BackupSectionCatalog.DataSections)
        {
            var count = counts.GetValueOrDefault(info.Section, 0);
            var accent = Color.FromArgb(info.AccentHex);

            var rowBorder = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#F7FAFF"),
                Stroke = isDark ? Color.FromArgb("#2A3D5E") : Color.FromArgb("#D0DCED"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(11, 9)
            };

            var grid = new Grid
            {
                ColumnDefinitions = [new ColumnDefinition(4), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
                ColumnSpacing = 10
            };

            grid.Add(new BoxView
            {
                Color = accent,
                WidthRequest = 4,
                CornerRadius = 2,
                VerticalOptions = LayoutOptions.Fill
            }, 0, 0);

            var textCol = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            var titleRow = new HorizontalStackLayout { Spacing = 6 };
            titleRow.Add(new Label { Text = info.DisplayName, FontFamily = "OpenSansSemibold", FontSize = 13.5, VerticalOptions = LayoutOptions.Center });
            titleRow.Add(new Border
            {
                BackgroundColor = accent.WithAlpha(isDark ? 0.25f : 0.16f),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(6, 1),
                VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = count.ToString(CultureInfo.InvariantCulture), FontSize = 10.5, FontFamily = "OpenSansSemibold", TextColor = accent }
            });
            textCol.Add(titleRow);

            var scopeNote = _activeVehicleOnly && !info.SupportsVehicleScope ? " · always all vehicles" : string.Empty;
            textCol.Add(new Label
            {
                Text = $"{info.Description}{scopeNote}",
                FontSize = 11,
                TextColor = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569")
            });
            grid.Add(textCol, 1, 0);

            var btn = new Button
            {
                Text = "Backup",
                FontSize = 12,
                Padding = new Thickness(12, 6),
                MinimumHeightRequest = 36,
                CornerRadius = 10,
                VerticalOptions = LayoutOptions.Center,
                BackgroundColor = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4"),
                BorderColor = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE"),
                BorderWidth = 1,
                TextColor = isDark ? Colors.White : Color.FromArgb("#0B1324")
            };
            var section = info.Section;
            btn.Clicked += async (_, _) => await RunSectionBackupAsync(section);
            grid.Add(btn, 2, 0);

            rowBorder.Content = grid;
            SectionsStack.Children.Add(rowBorder);
        }
    }

    private void BuildLocalBackupRows()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        LocalBackupsStack.Children.Clear();

#if ANDROID
        var files = Platforms.Android.AutoBackupService.ListLocalBackups(Platform.AppContext);
#else
        var files = new List<Platforms.Android.LocalBackupFile>();
#endif
        if (files.Count == 0)
        {
            LocalBackupsStack.Children.Add(new Label
            {
                Text = "No local backup files yet. Tap Create Complete Backup or any separate Backup button above.",
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569"),
                Margin = new Thickness(6, 12)
            });
            return;
        }

        foreach (var file in files.Take(20))
        {
            var accent = Color.FromArgb(file.AccentHex);
            var card = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#F7FAFF"),
                Stroke = isDark ? Color.FromArgb("#2A3D5E") : Color.FromArgb("#D0DCED"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(11, 9)
            };

            var stack = new VerticalStackLayout { Spacing = 7 };
            var head = new Grid
            {
                ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
                ColumnSpacing = 8
            };
            var info = new VerticalStackLayout { Spacing = 2 };
            info.Add(new Label
            {
                Text = file.FileName,
                FontSize = 12,
                FontFamily = "OpenSansSemibold",
                LineBreakMode = LineBreakMode.MiddleTruncation
            });
            info.Add(new Label
            {
                Text = $"{file.LastModifiedUtc.ToLocalTime():dd MMM yyyy, HH:mm} · {file.SizeText}{(file.IsZip ? " · ZIP" : " · JSON")}",
                FontSize = 11,
                TextColor = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569")
            });
            head.Add(info, 0, 0);
            head.Add(new Border
            {
                BackgroundColor = accent.WithAlpha(isDark ? 0.25f : 0.16f),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(7, 2),
                VerticalOptions = LayoutOptions.Start,
                Content = new Label { Text = file.KindLabel, FontSize = 10.5, FontFamily = "OpenSansSemibold", TextColor = accent }
            }, 1, 0);
            stack.Add(head);

            var actions = new HorizontalStackLayout { Spacing = 6 };
            var restoreBtn = new Button
            {
                Text = "Restore",
                FontSize = 11.5,
                MinimumHeightRequest = 32,
                Padding = new Thickness(11, 4),
                BackgroundColor = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"),
                TextColor = isDark ? Color.FromArgb("#041E1D") : Colors.White
            };
            var shareBtn = new Button
            {
                Text = "Share",
                FontSize = 11.5,
                MinimumHeightRequest = 32,
                Padding = new Thickness(11, 4),
                BackgroundColor = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4"),
                BorderColor = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE"),
                BorderWidth = 1,
                TextColor = isDark ? Colors.White : Color.FromArgb("#0B1324")
            };
            var delBtn = new Button
            {
                Text = "Delete",
                FontSize = 11.5,
                MinimumHeightRequest = 32,
                Padding = new Thickness(11, 4),
                BackgroundColor = Color.FromArgb("#E11D48"),
                TextColor = Colors.White
            };

            var captured = file;
            restoreBtn.Clicked += async (_, _) => await OpenRestoreForLocalFileAsync(captured);
            shareBtn.Clicked += async (_, _) => await ShareLocalBackupAsync(captured);
            delBtn.Clicked += async (_, _) => await DeleteLocalBackupAsync(captured);

            actions.Add(restoreBtn);
            actions.Add(shareBtn);
            actions.Add(delBtn);
            stack.Add(actions);

            card.Content = stack;
            LocalBackupsStack.Children.Add(card);
        }
    }

    private void OnAutoBackupToggled(object? sender, ToggledEventArgs e)
    {
        if (_loadingSwitch) return;
        var s = _state.Settings;
        s.AutoBackupEnabled = e.Value;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: false, triggerAutoBackup: false);
    }

    private async void OnScopeAllClicked(object? sender, EventArgs e)
    {
        if (!_activeVehicleOnly) return;
        _activeVehicleOnly = false;
        await RefreshAllAsync();
    }

    private async void OnScopeActiveClicked(object? sender, EventArgs e)
    {
        if (_activeVehicleOnly) return;
        _activeVehicleOnly = true;
        await RefreshAllAsync();
    }

    private async void OnRefreshLocalClicked(object? sender, EventArgs e) => await RefreshAllAsync();

    private async void OnCreateCompleteBackupClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        SetBusy(true, "Creating complete backup (.zip)…");
        try
        {
            var created = await _state.CreateCompleteBackupAsync();
            SetBusy(false);
            if (created == null)
            {
                await DisplayAlertAsync("Backup Failed", "Could not create the complete backup file.", "OK");
                return;
            }

            await RefreshAllAsync();
            var missingNote = created.MissingFiles > 0
                ? $"\n\nNote: {created.MissingFiles} missing attached file(s) were skipped."
                : string.Empty;
            var share = await DisplayAlertAsync(
                "Complete Backup Saved",
                $"Saved {created.FileName}\nIncludes {created.EmbeddedFiles} attached photo/document file(s) with checksum verification.\n\nLocation: {created.DisplayLocation}{missingNote}",
                "Share Copy",
                "Done");
            if (share)
                await Share.Default.RequestAsync(new ShareFileRequest { Title = "Car Pulse Complete Backup", File = new ShareFile(created.LocalPath, created.MimeType) });
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnQuickAutoSnapshotClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        SetBusy(true, "Saving snapshot…");
        try
        {
            var loc = await _state.TriggerAutoBackupAsync();
            SetBusy(false);
            await RefreshAllAsync();
            if (!string.IsNullOrWhiteSpace(loc))
                await DisplayAlertAsync("Snapshot Saved", $"Saved quick JSON snapshot to:\n{loc}", "OK");
            else
                await DisplayAlertAsync("Backup Failed", "Could not write snapshot file.", "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunSectionBackupAsync(BackupSection section)
    {
        if (_busy) return;
        var info = BackupSectionCatalog.Get(section);
        SetBusy(true, $"Backing up {info.DisplayName}…");
        try
        {
            var created = await _state.CreateSectionBackupAsync(section, _activeVehicleOnly);
            SetBusy(false);
            if (created == null)
            {
                await DisplayAlertAsync("Backup Failed", $"Could not back up {info.DisplayName}.", "OK");
                return;
            }

            await RefreshAllAsync();
            var filesNote = created.IsZip ? $" (includes {created.EmbeddedFiles} file(s))" : string.Empty;
            var share = await DisplayAlertAsync(
                $"{info.DisplayName} Backed Up",
                $"Saved {created.FileName}{filesNote}\n\nLocation: {created.DisplayLocation}",
                "Share Copy",
                "Done");
            if (share)
                await Share.Default.RequestAsync(new ShareFileRequest { Title = $"Car Pulse {info.DisplayName} Backup", File = new ShareFile(created.LocalPath, created.MimeType) });
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnImportFileClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select Car Pulse backup (.zip or .json)"
            });
            if (picked == null) return;

            SetBusy(true, "Inspecting backup…");
            var tempPath = System.IO.Path.Combine(FileSystem.CacheDirectory, $"cp_import_{Guid.NewGuid():N}{System.IO.Path.GetExtension(picked.FileName)}");
            await using (var src = await picked.OpenReadAsync())
            await using (var dst = File.Create(tempPath))
                await src.CopyToAsync(dst);

            BackupInspection inspection;
            await using (var fs = File.OpenRead(tempPath))
                inspection = BackupArchiveService.InspectStream(fs, picked.FileName, verifyEmbeddedChecksums: true);

            SetBusy(false);
            ShowRestoreSheet(inspection, tempPath, localFile: null);
        }
        catch (Exception ex)
        {
            SetBusy(false);
            await DisplayAlertAsync("Cannot Open Backup", ex.Message, "OK");
        }
    }

    private async Task OpenRestoreForLocalFileAsync(Platforms.Android.LocalBackupFile file)
    {
        if (_busy) return;
        SetBusy(true, "Verifying backup…");
        try
        {
            string tempPath = System.IO.Path.Combine(FileSystem.CacheDirectory, $"cp_local_{Guid.NewGuid():N}{(file.IsZip ? ".zip" : ".json")}");
            await using (var src = Platforms.Android.AutoBackupService.OpenReadStream(Platform.AppContext, file))
            await using (var dst = File.Create(tempPath))
                await src.CopyToAsync(dst);

            BackupInspection inspection;
            await using (var fs = File.OpenRead(tempPath))
                inspection = BackupArchiveService.InspectStream(fs, file.FileName, verifyEmbeddedChecksums: true);

            SetBusy(false);
            ShowRestoreSheet(inspection, tempPath, file);
        }
        catch (Exception ex)
        {
            SetBusy(false);
            await DisplayAlertAsync("Cannot Read Backup", ex.Message, "OK");
        }
    }

    private void ShowRestoreSheet(BackupInspection inspection, string tempPath, Platforms.Android.LocalBackupFile? localFile)
    {
        CleanupPendingRestore();
        _pendingInspection = inspection;
        _pendingTempFilePath = tempPath;
        _pendingLocalFile = localFile;

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        RestoreFileNameLabel.Text = inspection.FileName;
        var ver = string.IsNullOrWhiteSpace(inspection.Backup.AppVersion) ? "unknown version" : $"v{inspection.Backup.AppVersion}";
        var scope = string.IsNullOrWhiteSpace(inspection.Backup.VehicleFilterName) ? "All vehicles" : inspection.Backup.VehicleFilterName;
        var filesInfo = inspection.IsZip ? $" · {inspection.EmbeddedFileCount} file(s)" : string.Empty;
        RestoreMetaLabel.Text = $"{inspection.Backup.ExportedAtUtc.ToLocalTime():dd MMM yyyy, HH:mm} · {ver} · {scope}{filesInfo}";

        if (inspection.IntegrityIssues.Count > 0)
        {
            RestoreIntegrityBadge.BackgroundColor = Color.FromArgb("#E11D48").WithAlpha(0.2f);
            RestoreIntegrityLabel.TextColor = isDark ? Color.FromArgb("#FDA4AF") : Color.FromArgb("#BE123C");
            RestoreIntegrityLabel.Text = $"⚠ {inspection.IntegrityIssues.Count} integrity issue(s) found";
        }
        else if (inspection.IsZip && inspection.Manifest != null)
        {
            RestoreIntegrityBadge.BackgroundColor = Color.FromArgb("#10B981").WithAlpha(0.2f);
            RestoreIntegrityLabel.TextColor = isDark ? Color.FromArgb("#6EE7B7") : Color.FromArgb("#047857");
            RestoreIntegrityLabel.Text = "✓ Checksum verified";
        }
        else
        {
            RestoreIntegrityBadge.BackgroundColor = Color.FromArgb("#38BDF8").WithAlpha(0.2f);
            RestoreIntegrityLabel.TextColor = isDark ? Color.FromArgb("#7DD3FC") : Color.FromArgb("#0369A1");
            RestoreIntegrityLabel.Text = "Valid JSON backup";
        }

        _restoreModes = inspection.IsComplete
            ?
            [
                (BackupRestoreMode.ReplaceAll, "Full Restore (Replace All Data)", "Replaces everything in the app with this backup."),
                (BackupRestoreMode.MergeSelected, "Merge Selected Sections", "Keeps your current data and adds/updates the checked sections."),
                (BackupRestoreMode.ReplaceSelected, "Replace Selected Sections Only", "Replaces only the checked sections; everything else stays safe.")
            ]
            :
            [
                (BackupRestoreMode.MergeSelected, "Merge (Keep Existing — Recommended)", "Adds new entries and updates matching ones without deleting current data."),
                (BackupRestoreMode.ReplaceSelected, "Replace This Section Only", string.IsNullOrWhiteSpace(inspection.Backup.VehicleFilterName)
                    ? "Replaces only the checked section(s); other app data stays safe."
                    : $"Replaces this section for {inspection.Backup.VehicleFilterName} only; other vehicles and data stay safe.")
            ];

        RestoreModePicker.ItemsSource = _restoreModes.Select(m => m.Label).ToList();
        RestoreModePicker.SelectedIndex = 0;

        // Build checkbox list of sections available inside the file
        _restoreCheckBoxes.Clear();
        RestoreSectionsStack.Children.Clear();
        foreach (var sec in inspection.AvailableSections)
        {
            var info = BackupSectionCatalog.Get(sec);
            var detail = BackupSectionCatalog.GetDetailText(inspection.Backup, sec);
            var cb = new CheckBox
            {
                IsChecked = true,
                Color = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"),
                VerticalOptions = LayoutOptions.Center
            };
            cb.CheckedChanged += (_, _) => UpdateRestoreUiState();
            _restoreCheckBoxes[sec] = cb;

            var row = new Grid
            {
                ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)],
                ColumnSpacing = 6
            };
            row.Add(cb, 0, 0);
            var txt = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
            txt.Add(new Label { Text = info.DisplayName, FontSize = 13, FontFamily = "OpenSansSemibold" });
            txt.Add(new Label { Text = detail, FontSize = 11, TextColor = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569") });
            row.Add(txt, 1, 0);
            RestoreSectionsStack.Children.Add(row);
        }

        TargetVehiclePicker.ItemsSource = _allVehicles.Select(v => v.Name).ToList();
        var activeIdx = _allVehicles.FindIndex(v => _activeVehicle != null && v.Id == _activeVehicle.Id);
        TargetVehiclePicker.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;

        UpdateRestoreUiState();
        RestoreOverlay.IsVisible = true;
    }

    private void OnRestoreModeChanged(object? sender, EventArgs e) => UpdateRestoreUiState();

    private void UpdateRestoreUiState()
    {
        if (_pendingInspection == null || RestoreModePicker.SelectedIndex < 0 || RestoreModePicker.SelectedIndex >= _restoreModes.Count)
            return;

        var mode = _restoreModes[RestoreModePicker.SelectedIndex];
        RestoreModeHintLabel.Text = mode.Hint;

        var isFullReplace = mode.Mode == BackupRestoreMode.ReplaceAll;
        foreach (var kv in _restoreCheckBoxes)
        {
            if (isFullReplace)
                kv.Value.IsChecked = true;
            kv.Value.IsEnabled = !isFullReplace;
        }

        ConfirmRestoreBtn.BackgroundColor = isFullReplace || mode.Mode == BackupRestoreMode.ReplaceSelected
            ? Color.FromArgb("#E11D48")
            : (Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"));
        ConfirmRestoreBtn.TextColor = isFullReplace || mode.Mode == BackupRestoreMode.ReplaceSelected
            ? Colors.White
            : (Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#041E1D") : Colors.White);

        // Show target vehicle selector if partial restore contains records for a vehicle not currently in Garage
        var showTarget = false;
        if (!isFullReplace && _allVehicles.Count > 0)
        {
            var existingIds = _allVehicles.Select(v => v.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var backupVehIds = _pendingInspection.Backup.Vehicles.Select(v => v.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var checkedSections = _restoreCheckBoxes.Where(kv => kv.Value.IsChecked).Select(kv => kv.Key).ToHashSet();

            bool HasUnmatched(IEnumerable<string> vids) =>
                vids.Any(id => !string.IsNullOrWhiteSpace(id) && !existingIds.Contains(id) && !backupVehIds.Contains(id));

            showTarget =
                (checkedSections.Contains(BackupSection.Refuels) && HasUnmatched(_pendingInspection.Backup.FuelEntries.Select(x => x.VehicleId))) ||
                (checkedSections.Contains(BackupSection.Expenses) && HasUnmatched(_pendingInspection.Backup.ExpenseEntries.Select(x => x.VehicleId))) ||
                (checkedSections.Contains(BackupSection.Trips) && HasUnmatched(_pendingInspection.Backup.Trips.Select(x => x.VehicleId))) ||
                (checkedSections.Contains(BackupSection.Reminders) && HasUnmatched(_pendingInspection.Backup.Reminders.Select(x => x.VehicleId))) ||
                (checkedSections.Contains(BackupSection.Planner) && HasUnmatched(_pendingInspection.Backup.PlannerTasks.Select(x => x.VehicleId).Concat(_pendingInspection.Backup.Checklists.Select(c => c.VehicleId)))) ||
                (checkedSections.Contains(BackupSection.Tyres) && HasUnmatched(_pendingInspection.Backup.TyreLogs.Select(x => x.VehicleId))) ||
                (checkedSections.Contains(BackupSection.Documents) && HasUnmatched(_pendingInspection.Backup.Documents.Select(x => x.VehicleId)));
        }
        TargetVehicleBlock.IsVisible = showTarget;
    }

    private void OnCancelRestoreClicked(object? sender, EventArgs e)
    {
        RestoreOverlay.IsVisible = false;
        CleanupPendingRestore();
    }

    private async void OnConfirmRestoreClicked(object? sender, EventArgs e)
    {
        if (_busy || _pendingInspection == null || string.IsNullOrWhiteSpace(_pendingTempFilePath) || !File.Exists(_pendingTempFilePath))
            return;

        if (_pendingInspection.IntegrityIssues.Count > 0)
        {
            var proceed = await DisplayAlertAsync(
                "Integrity Warning",
                string.Join("\n", _pendingInspection.IntegrityIssues.Take(3)) + "\n\nRestore anyway?",
                "Restore Anyway",
                "Cancel");
            if (!proceed) return;
        }

        var mode = _restoreModes[Math.Max(0, RestoreModePicker.SelectedIndex)].Mode;
        var selectedSections = mode == BackupRestoreMode.ReplaceAll
            ? _pendingInspection.AvailableSections.ToList()
            : _restoreCheckBoxes.Where(kv => kv.Value.IsChecked).Select(kv => kv.Key).ToList();

        if (selectedSections.Count == 0)
        {
            await DisplayAlertAsync("Nothing Selected", "Check at least one data section to restore.", "OK");
            return;
        }

        if (mode is BackupRestoreMode.ReplaceAll or BackupRestoreMode.ReplaceSelected)
        {
            var label = mode == BackupRestoreMode.ReplaceAll
                ? "This will replace all current app data with this backup."
                : "This will replace the selected section(s) with this backup. Other data stays untouched.";
            var ok = await DisplayAlertAsync("Confirm Replace", $"{label}\n\nA safety snapshot will be saved first.", "Replace", "Cancel");
            if (!ok) return;
        }

        string? fallbackVehicleId = null;
        if (TargetVehicleBlock.IsVisible && TargetVehiclePicker.SelectedIndex >= 0 && TargetVehiclePicker.SelectedIndex < _allVehicles.Count)
            fallbackVehicleId = _allVehicles[TargetVehiclePicker.SelectedIndex].Id;
        else
            fallbackVehicleId = _activeVehicle?.Id;

        RestoreOverlay.IsVisible = false;
        SetBusy(true, "Restoring backup…");
        try
        {
            CarPulseDatabaseSummaryWrapper? resultText = null;
            await using (var fs = File.OpenRead(_pendingTempFilePath))
            {
                var summary = await _state.RestoreFromStreamAsync(fs, _pendingInspection, selectedSections, mode, fallbackVehicleId);
                resultText = new CarPulseDatabaseSummaryWrapper(summary.ToReadableString());
            }

            SetBusy(false);
            CleanupPendingRestore();
            await RefreshAllAsync();
            await DisplayAlertAsync("Restore Complete", resultText.Text, "OK");
        }
        catch (Exception ex)
        {
            SetBusy(false);
            await DisplayAlertAsync("Restore Failed", ex.Message, "OK");
        }
    }

    private sealed record CarPulseDatabaseSummaryWrapper(string Text);

    private async Task ShareLocalBackupAsync(Platforms.Android.LocalBackupFile file)
    {
        if (_busy) return;
        SetBusy(true, "Preparing file…");
        try
        {
            var path = await Platforms.Android.AutoBackupService.GetShareableFilePathAsync(Platform.AppContext, file);
            SetBusy(false);
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = file.FileName,
                File = new ShareFile(path, file.IsZip ? "application/zip" : "application/json")
            });
        }
        catch (Exception ex)
        {
            SetBusy(false);
            await DisplayAlertAsync("Share Failed", ex.Message, "OK");
        }
    }

    private async Task DeleteLocalBackupAsync(Platforms.Android.LocalBackupFile file)
    {
        var ok = await DisplayAlertAsync("Delete Backup", $"Delete {file.FileName}?", "Delete", "Cancel");
        if (!ok) return;
        Platforms.Android.AutoBackupService.DeleteLocalBackup(Platform.AppContext, file);
        BuildLocalBackupRows();
    }

    private void SetBusy(bool busy, string message = "Working…")
    {
        _busy = busy;
        BusyLabel.Text = message;
        BusyOverlay.IsVisible = busy;
    }

    private void CleanupPendingRestore()
    {
        _pendingInspection = null;
        _pendingLocalFile = null;
        if (!string.IsNullOrWhiteSpace(_pendingTempFilePath))
        {
            try { if (File.Exists(_pendingTempFilePath)) File.Delete(_pendingTempFilePath); } catch { }
            _pendingTempFilePath = null;
        }
    }
}
