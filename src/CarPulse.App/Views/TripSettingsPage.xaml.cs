using CarPulse.App.Services;
using CarPulse.Core.Models;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class TripSettingsPage : ContentPage
{
    private readonly AppStateService _state;
    private bool _loading;

    public TripSettingsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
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
        RefreshBatteryStatus();
        await LoadSavedPlacesAsync();
        await LoadZonesAsync();
    }

    private void RefreshBatteryStatus()
    {
#if ANDROID
        var ok = Platforms.Android.TripRecordingService.IsBatteryUnrestricted(Platform.AppContext);
        BatteryStatusLabel.Text = ok
            ? "Background battery: Unrestricted"
            : "Background battery: Optimized (may stop recording)";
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
            await DisplayAlertAsync("Location", bg == PermissionStatus.Granted ? "Background location granted." : "Foreground location granted. For auto-record while closed, pick 'Allow all the time' in Android App Info → Permissions → Location.", "OK");
        }
    }

    private async void OnGrantBluetoothClicked(object? sender, EventArgs e)
    {
        var ok = await Permissions.RequestAsync<Permissions.Bluetooth>();
        await DisplayAlertAsync("Bluetooth", ok == PermissionStatus.Granted ? "Bluetooth permission granted." : "Bluetooth permission denied. Auto-record on connect requires it.", "OK");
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
        Platforms.Android.TripRecordingService.OpenBatterySettings(Platform.AppContext);
#endif
    }

    private async void OnOpenGarageClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(VehiclesPage));
}
