using CarPulse.App.Services;
using CarPulse.Core.Models;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class TripSettingsPage : ContentPage
{
    private readonly AppStateService _state;
    private readonly TripRecorderManager _recorder;
    private bool _loading;

    public TripSettingsPage(AppStateService state, TripRecorderManager recorder)
    {
        InitializeComponent();
        _state = state;
        _recorder = recorder;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _loading = true;
        var s = _state.Settings;
        StandstillEntry.Text = Math.Clamp(s.TripStandstillMinutes, 2, 120).ToString();
        AutoClubSwitch.IsToggled = s.TripAutoClubEnabled;
        ClubMaxLegEntry.Text = Math.Clamp(s.TripClubMaxLegKm, 1, 100).ToString("0.#");
        ClubMaxGapEntry.Text = Math.Clamp(s.TripClubMaxGapMinutes, 5, 360).ToString();
        ClubMaxSpanHrsEntry.Text = Math.Clamp(s.TripClubMaxSpanMinutes / 60.0, 0.5, 12).ToString("0.#");
        LookupPlacesSwitch.IsToggled = s.TripLookupPlaceNames;
        HidePrivacySwitch.IsToggled = s.TripHidePrivacyZonesInApp;
        _loading = false;
        await _state.SyncBluetoothWatchListAsync();
        RefreshAutoStartChecklist();
        RefreshAutoStartLog();
        await LoadSavedPlacesAsync();
        await LoadZonesAsync();
    }

    private void RefreshAutoStartChecklist()
    {
        ChecklistStack.Children.Clear();
#if ANDROID
        var ctx = Platform.AppContext;
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var watched = Platforms.Android.AutoStartPreferences.GetWatchedVehicles();
        var hasCarBt = watched.Count > 0;
        var btPerm = Platforms.Android.BluetoothDeviceHelper.HasConnectPermission(ctx);
        var bgLoc = Platforms.Android.TripRecordingService.HasBackgroundLocationPermission(ctx);
        var batOk = Platforms.Android.TripRecordingService.IsBatteryUnrestricted(ctx);
        var notifOk = Platforms.Android.LocalNotificationService.HasPermission(ctx);
        var overlayOk = Platforms.Android.TripRecordingService.CanDrawOverlays(ctx);
        var cdmOk = hasCarBt && watched.All(w => Platforms.Android.CompanionDeviceHelper.IsAddressAssociated(ctx, w.Address));

        void AddRow(bool ok, string title, string detail)
        {
            var color = ok
                ? (isDark ? Color.FromArgb("#34D399") : Color.FromArgb("#047857"))
                : (isDark ? Color.FromArgb("#FBBF24") : Color.FromArgb("#B45309"));
            var bg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#F1F5F9");
            var row = new Grid { ColumnDefinitions = [new ColumnDefinition(22), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 6 };
            row.Add(new Label { Text = ok ? "✓" : "⚠", TextColor = color, FontFamily = "OpenSansSemibold", FontSize = 14, VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center }, 0, 0);
            var col = new VerticalStackLayout { Spacing = 1 };
            col.Add(new Label { Text = title, FontSize = 12.5, FontFamily = "OpenSansSemibold" });
            col.Add(new Label { Text = detail, FontSize = 11, TextColor = color });
            row.Add(col, 1, 0);
            ChecklistStack.Children.Add(new Border { BackgroundColor = bg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(9, 6), Content = row });
        }

        AddRow(hasCarBt, "Car Bluetooth configured", hasCarBt ? string.Join(", ", watched.Select(w => w.VehicleName)) : "Pick your car BT in My Garage → Edit");
        AddRow(btPerm, "Bluetooth permission", btPerm ? "Allowed" : "Tap 'Grant Bluetooth'");
        AddRow(bgLoc, "Location (Allow all the time)", bgLoc ? "Allowed for background GPS" : "Required — tap 'Grant Location'");
        AddRow(batOk, "Background battery / activity", batOk ? "Unrestricted" : "Optimized — tap 'Allow Background'");
        AddRow(cdmOk, "Background car wake (Companion Device)", cdmOk ? "Linked & observing" : (hasCarBt ? "Tap 'Link Car BT Wake' below" : "Pick a car BT device first"));
        AddRow(overlayOk, "Display over other apps (auto-open)", overlayOk ? "Allowed — opens Trips on connect" : "Tap 'Allow Auto-Open' so Car Pulse opens automatically");
        AddRow(notifOk, "Notifications", notifOk ? "Allowed (shows live trip)" : "Needed for background recording bar");

        AllowBgBtn.Text = batOk ? "Battery Settings" : "Allow Background";
        LinkBtBtn.Text = cdmOk ? "BT Wake Linked" : "Link Car BT Wake";
        AllowOverlayBtn.Text = overlayOk ? "Auto-Open Allowed (Overlay)" : "Allow Auto-Open Over Other Apps";
#endif
    }

    private void RefreshAutoStartLog()
    {
        AutoStartLogStack.Children.Clear();
#if ANDROID
        var events = Platforms.Android.AutoStartPreferences.GetRecentEvents();
        if (events.Count == 0)
        {
            AutoStartLogStack.Children.Add(new Label { Text = "No auto-start events recorded yet.", Style = (Style)Application.Current!.Resources["MutedLabel"], FontSize = 11.5 });
            return;
        }
        foreach (var e in events)
            AutoStartLogStack.Children.Add(new Label { Text = e, Style = (Style)Application.Current!.Resources["MutedLabel"], FontSize = 11 });
#endif
    }

    private async Task LoadSavedPlacesAsync()
    {
        SavedPlacesStack.Children.Clear();
        var places = await _state.Database.GetSavedPlacesAsync();
        if (places.Count == 0)
        {
            SavedPlacesStack.Children.Add(new Label { Text = "No saved places yet. Stand at a spot and tap '+ Add Current', or save one from Trip Details.", Style = (Style)Application.Current!.Resources["MutedLabel"], FontSize = 12 });
            return;
        }
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var rowBg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#F1F5F9");
        foreach (var p in places)
        {
            var g = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var info = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
            info.Add(new Label { Text = p.Name, FontFamily = "OpenSansSemibold", FontSize = 13 });
            info.Add(new Label { Text = $"{p.Lat:0.####}, {p.Lon:0.####} · {p.RadiusMeters:0} m radius", FontSize = 11, Style = (Style)Application.Current!.Resources["MutedLabel"] });
            g.Add(info, 0, 0);
            var del = new Button { Text = "Remove", FontSize = 11, Padding = new Thickness(10, 4), MinimumHeightRequest = 32, Style = (Style)Application.Current!.Resources["DangerButton"] };
            var pid = p.Id;
            del.Clicked += async (_, _) =>
            {
                await _state.Database.DeleteSavedPlaceAsync(pid);
                await LoadSavedPlacesAsync();
            };
            g.Add(del, 1, 0);
            SavedPlacesStack.Children.Add(new Border
            {
                BackgroundColor = rowBg,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 8),
                Content = g
            });
        }
    }

    private async Task LoadZonesAsync()
    {
        ZonesStack.Children.Clear();
        var zones = await _state.Database.GetPrivacyZonesAsync();
        if (zones.Count == 0)
        {
            ZonesStack.Children.Add(new Label { Text = "No privacy zones yet. Stand at Home or Work and tap '+ Add Current'.", Style = (Style)Application.Current!.Resources["MutedLabel"], FontSize = 12 });
            return;
        }

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var rowBg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#F1F5F9");
        foreach (var z in zones)
        {
            var g = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var info = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
            info.Add(new Label { Text = z.Name, FontFamily = "OpenSansSemibold", FontSize = 13 });
            info.Add(new Label { Text = $"{z.Lat:0.####}, {z.Lon:0.####} · {z.RadiusMeters:0} m radius", FontSize = 11, Style = (Style)Application.Current!.Resources["MutedLabel"] });
            g.Add(info, 0, 0);
            var del = new Button { Text = "Remove", FontSize = 11, Padding = new Thickness(10, 4), MinimumHeightRequest = 32, Style = (Style)Application.Current!.Resources["DangerButton"] };
            var zid = z.Id;
            del.Clicked += async (_, _) =>
            {
                await _state.Database.DeletePrivacyZoneAsync(zid);
                await LoadZonesAsync();
            };
            g.Add(del, 1, 0);
            ZonesStack.Children.Add(new Border
            {
                BackgroundColor = rowBg,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 8),
                Content = g
            });
        }
    }

    private void OnPrefsChanged(object? sender, ToggledEventArgs e)
    {
        if (_loading) return;
        var s = _state.Settings;
        s.TripAutoClubEnabled = AutoClubSwitch.IsToggled;
        s.TripLookupPlaceNames = LookupPlacesSwitch.IsToggled;
        s.TripHidePrivacyZonesInApp = HidePrivacySwitch.IsToggled;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: false, triggerAutoBackup: false);
    }

    private async void OnSaveSettingsClicked(object? sender, EventArgs e)
    {
        var s = _state.Settings;
        if (int.TryParse(StandstillEntry.Text?.Trim(), out var mins))
            s.TripStandstillMinutes = Math.Clamp(mins, 2, 120);
        s.TripAutoClubEnabled = AutoClubSwitch.IsToggled;
        if (double.TryParse(ClubMaxLegEntry.Text?.Trim(), out var legKm))
            s.TripClubMaxLegKm = Math.Clamp(legKm, 1, 100);
        if (int.TryParse(ClubMaxGapEntry.Text?.Trim(), out var gapMin))
            s.TripClubMaxGapMinutes = Math.Clamp(gapMin, 5, 360);
        if (double.TryParse(ClubMaxSpanHrsEntry.Text?.Trim(), out var spanHrs))
            s.TripClubMaxSpanMinutes = (int)Math.Clamp(Math.Round(spanHrs * 60), 30, 720);
        s.TripLookupPlaceNames = LookupPlacesSwitch.IsToggled;
        s.TripHidePrivacyZonesInApp = HidePrivacySwitch.IsToggled;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: false, triggerAutoBackup: false);
        await DisplayAlertAsync("Saved", "Trip settings saved.", "OK");
    }

    private async void OnClubExistingClicked(object? sender, EventArgs e)
    {
        ClubExistingBtn.IsEnabled = false;
        ClubExistingBtn.Text = "Processing…";
        try
        {
            var s = _state.Settings;
            if (double.TryParse(ClubMaxLegEntry.Text?.Trim(), out var legKm))
                s.TripClubMaxLegKm = Math.Clamp(legKm, 1, 100);
            if (int.TryParse(ClubMaxGapEntry.Text?.Trim(), out var gapMin))
                s.TripClubMaxGapMinutes = Math.Clamp(gapMin, 5, 360);
            if (double.TryParse(ClubMaxSpanHrsEntry.Text?.Trim(), out var spanHrs))
                s.TripClubMaxSpanMinutes = (int)Math.Clamp(Math.Round(spanHrs * 60), 30, 720);
            _state.SaveSettings(s, scheduleNotifications: false, triggerSync: false, triggerAutoBackup: false);

            var allTrips = await _state.Database.GetAllTripsAsync();
            var items = new List<(CarPulse.Core.Models.TripEntry Trip, List<TripPoint> Points)>();
            foreach (var t in allTrips)
            {
                var pts = t.RecordedViaGps ? await _state.Database.GetTripTrackAsync(t.Id) : [];
                items.Add((t, pts));
            }

            var (kept, deletedIds, mergeCount, recalcCount) = CarPulse.Core.Services.TripAnalyticsService.ClubTripSequence(
                items, s.TripClubMaxLegKm, s.TripClubMaxGapMinutes, s.TripClubMaxSpanMinutes);

            foreach (var (trip, pts) in kept)
            {
                await _state.Database.SaveTripAsync(trip);
                if (pts.Count > 0)
                    await _state.Database.SaveTripTrackAsync(trip.Id, trip.VehicleId, pts);
            }
            foreach (var id in deletedIds)
                await _state.Database.DeleteTripAsync(id);

            _state.NotifyDataChanged();
            await DisplayAlertAsync("Done", $"Merged {mergeCount} trip(s) and cleaned speed/stats on {recalcCount} trip(s).", "OK");
        }
        finally
        {
            ClubExistingBtn.Text = "Club & Fix Existing Trips";
            ClubExistingBtn.IsEnabled = true;
        }
    }

    private async void OnAddZoneHereClicked(object? sender, EventArgs e)
    {
        var status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
        {
            await DisplayAlertAsync("Location Needed", "Allow location access to add your current spot as a privacy zone.", "OK");
            return;
        }
        var loc = await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10)));
        if (loc == null)
        {
            await DisplayAlertAsync("GPS Unavailable", "Could not read your current location. Try outdoors and tap again.", "OK");
            return;
        }
        var name = await DisplayPromptAsync("Privacy Zone", "Name this place (e.g. Home, Work):", "Save", "Cancel", initialValue: "Home", maxLength: 40);
        if (string.IsNullOrWhiteSpace(name)) return;
        var radStr = await DisplayPromptAsync("Radius (meters)", "Route points inside this radius are hidden on export:", "Save", "Cancel", initialValue: "300", keyboard: Keyboard.Numeric);
        var rad = double.TryParse(radStr, out var r) ? Math.Clamp(r, 50, 2000) : 300;
        await _state.Database.SavePrivacyZoneAsync(new PrivacyZone { Name = name.Trim(), Lat = loc.Latitude, Lon = loc.Longitude, RadiusMeters = rad });
        await LoadZonesAsync();
    }

    private async void OnGrantLocationClicked(object? sender, EventArgs e)
    {
        var fg = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        if (fg == PermissionStatus.Granted)
        {
            var bg = await Permissions.RequestAsync<Permissions.LocationAlways>();
            await DisplayAlertAsync("Location", bg == PermissionStatus.Granted ? "Background location granted ('Allow all the time')." : "Foreground location granted. For auto-record while closed, pick 'Allow all the time' in Android App Info → Permissions → Location.", "OK");
        }
        RefreshAutoStartChecklist();
    }

    private async void OnGrantBluetoothClicked(object? sender, EventArgs e)
    {
        var ok = await Permissions.RequestAsync<Permissions.Bluetooth>();
        await DisplayAlertAsync("Bluetooth", ok == PermissionStatus.Granted ? "Bluetooth permission granted." : "Bluetooth permission denied. Auto-record on connect requires it.", "OK");
        RefreshAutoStartChecklist();
    }

    private async void OnLinkCompanionClicked(object? sender, EventArgs e)
    {
#if ANDROID
        await _state.SyncBluetoothWatchListAsync();
        var watched = Platforms.Android.AutoStartPreferences.GetWatchedVehicles();
        if (watched.Count == 0)
        {
            await DisplayAlertAsync("No Car Bluetooth", "Enable Auto-record and select your car's Bluetooth device in My Garage → Edit first.", "OK");
            return;
        }
        if (MainActivity.Current == null) return;

        var target = watched[0];
        if (watched.Count > 1)
        {
            var names = watched.Select(w => w.VehicleName).ToArray();
            var picked = await DisplayActionSheetAsync("Link Vehicle for Background Wake", "Cancel", null, names);
            var idx = Array.IndexOf(names, picked);
            if (idx < 0) return;
            target = watched[idx];
        }

        var (ok, msg) = await Platforms.Android.CompanionDeviceHelper.RequestAssociateAsync(
            MainActivity.Current, target.Address, target.VehicleName);
        await DisplayAlertAsync(ok ? "Linked" : "Not Linked", msg, "OK");
        RefreshAutoStartChecklist();
        RefreshAutoStartLog();
#else
        await Task.CompletedTask;
#endif
    }

    private async void OnCheckBtNowClicked(object? sender, EventArgs e)
    {
        await _state.SyncBluetoothWatchListAsync();
        var started = await _recorder.CheckActiveBluetoothAndMaybeStartAsync(_state, "Manual Check");
        RefreshAutoStartLog();
        if (started)
            await DisplayAlertAsync("Recording Started", "Detected your car's active Bluetooth connection and started recording.", "OK");
        else if (_recorder.Current.IsRecording)
            await DisplayAlertAsync("Already Recording", "A trip is already being recorded.", "OK");
        else if (_recorder.PendingGps == null)
            await DisplayAlertAsync("Not Connected", "No configured car Bluetooth device appears connected right now. Check the activity log below for details.", "OK");
    }

    private void OnClearLogClicked(object? sender, EventArgs e)
    {
#if ANDROID
        Platforms.Android.AutoStartPreferences.ClearEvents();
#endif
        RefreshAutoStartLog();
    }

    private async void OnAddSavedPlaceHereClicked(object? sender, EventArgs e)
    {
        var status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
        {
            await DisplayAlertAsync("Location Needed", "Allow location access to save your current place.", "OK");
            return;
        }
        var loc = await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10)));
        if (loc == null)
        {
            await DisplayAlertAsync("GPS Unavailable", "Could not read your current location. Try outdoors and tap again.", "OK");
            return;
        }
        var name = await DisplayPromptAsync("Saved Place", "Name this place (e.g. Viveknagar, Khandeshwari Naka):", "Save", "Cancel", maxLength: 50);
        if (string.IsNullOrWhiteSpace(name)) return;
        var radStr = await DisplayPromptAsync("Radius (meters)", "Match radius around this spot:", "Save", "Cancel", initialValue: "150", keyboard: Keyboard.Numeric);
        var rad = double.TryParse(radStr, out var r) ? Math.Clamp(r, 30, 1000) : 150;
        await _state.Database.SavePlaceAsync(new SavedPlace { Name = name.Trim(), Lat = loc.Latitude, Lon = loc.Longitude, RadiusMeters = rad });
        await LoadSavedPlacesAsync();
    }

    private void OnBatterySettingsClicked(object? sender, EventArgs e)
    {
#if ANDROID
        Platforms.Android.TripRecordingService.RequestIgnoreBatteryOptimizations(Platform.AppContext);
#endif
    }

    private void OnAllowOverlayClicked(object? sender, EventArgs e)
    {
#if ANDROID
        Platforms.Android.TripRecordingService.OpenOverlaySettings(Platform.AppContext);
#endif
    }

    private async void OnOpenGarageClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(VehiclesPage));
}
