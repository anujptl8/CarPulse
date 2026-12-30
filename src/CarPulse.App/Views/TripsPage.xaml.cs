using System.Globalization;
using System.Text.Json;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CarPulse.App.Views;

public partial class TripsPage : ContentPage
{
    private readonly AppStateService _state;
    private readonly TripRecorderManager _recorder;
    private List<TripEntry> _allTrips = [];
    private Dictionary<string, string> _vehicleNames = [];
    private ParkedLocation? _parked;
    private Vehicle? _activeVehicle;
    private bool _showAllVehicles;
    private bool _liveMapLoaded;
    private readonly HashSet<string> _placeBackfillAttempted = new(StringComparer.OrdinalIgnoreCase);
    private bool _backfillRunning;

    public TripsPage(AppStateService state, TripRecorderManager recorder)
    {
        InitializeComponent();
        _state = state;
        _recorder = recorder;
        _recorder.StateChanged += OnRecorderStateChanged;
        _state.DataChanged += OnDataChanged;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var recovered = await _recorder.RecoverInterruptedTripAsync(_state);
        if (recovered != null)
            await DisplayAlertAsync("Trip Recovered", $"Recovered your interrupted drive ({recovered.DistanceKm:0.##} km).", "OK");
        await LoadAsync();
        RenderLiveState(_recorder.Current);
        _ = _recorder.CheckActiveBluetoothAndMaybeStartAsync(_state, "Trips Open");
        _ = MaybePromptBackgroundActivityAsync();
    }

    private async Task MaybePromptBackgroundActivityAsync()
    {
#if ANDROID
        if (Platforms.Android.AutoStartPreferences.HasPromptedBackgroundSetup) return;
        var watched = Platforms.Android.AutoStartPreferences.GetWatchedVehicles();
        if (watched.Count == 0) return;

        var bgLocOk = Platforms.Android.TripRecordingService.HasBackgroundLocationPermission(Platform.AppContext);
        var batteryOk = Platforms.Android.TripRecordingService.IsBatteryUnrestricted(Platform.AppContext);
        var cdmOk = Platforms.Android.CompanionDeviceHelper.IsAddressAssociated(Platform.AppContext, watched[0].Address);
        if (bgLocOk && batteryOk && cdmOk) return;

        Platforms.Android.AutoStartPreferences.HasPromptedBackgroundSetup = true;
        var open = await DisplayAlertAsync(
            "Allow Background Auto-Start",
            "To start trips automatically when you connect to your car's Bluetooth—even when Car Pulse is closed—allow:\n\n• Location: Allow all the time\n• Battery / Background activity: Unrestricted\n• Link your car Bluetooth for background wake",
            "Set Up Now",
            "Later");
        if (open)
            await Shell.Current.GoToAsync(nameof(TripSettingsPage));
#else
        await Task.CompletedTask;
#endif
    }

    private void OnDataChanged() => MainThread.BeginInvokeOnMainThread(async () => await LoadAsync());

    private void OnRecorderStateChanged(LiveTripSnapshot snap) =>
        MainThread.BeginInvokeOnMainThread(() => RenderLiveState(snap));

    private async Task LoadAsync()
    {
        _activeVehicle = await _state.EnsureActiveVehicleAsync();
        var vehicles = await _state.Database.GetVehiclesAsync(includeArchived: true);
        _vehicleNames = vehicles.ToDictionary(v => v.Id, v => v.Name);
        ScopeBtn.Text = _showAllVehicles ? "All Cars" : _activeVehicle.Name;

        _allTrips = _showAllVehicles
            ? await _state.Database.GetAllTripsAsync()
            : await _state.Database.GetTripsAsync(_activeVehicle.Id);

        _parked = await _state.Database.GetParkedLocationAsync(_activeVehicle.Id);
        RenderParkedCard();
        RenderTrips();
        _ = BackfillMissingPlacesAsync();
    }

    private async Task BackfillMissingPlacesAsync()
    {
        if (_backfillRunning || !_state.Settings.TripLookupPlaceNames) return;
        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;

        var pending = _allTrips
            .Where(t => t.RecordedViaGps &&
                        (string.IsNullOrWhiteSpace(t.StartPlace) || string.IsNullOrWhiteSpace(t.EndPlace)) &&
                        (t.StartLat.HasValue || t.EndLat.HasValue) &&
                        !_placeBackfillAttempted.Contains(t.Id))
            .Take(5)
            .ToList();
        if (pending.Count == 0) return;

        _backfillRunning = true;
        try
        {
            var zones = await _state.Database.GetPrivacyZonesAsync();
            var savedPlaces = await _state.Database.GetSavedPlacesAsync();
            var anyUpdated = false;
            foreach (var t in pending)
            {
                _placeBackfillAttempted.Add(t.Id);
                var changed = false;
                if (string.IsNullOrWhiteSpace(t.StartPlace) && t.StartLat.HasValue && t.StartLon.HasValue)
                {
                    var s = await PlaceLookupService.ResolveFriendlyPlaceAsync(t.StartLat.Value, t.StartLon.Value, zones, true, savedPlaces);
                    if (!string.IsNullOrWhiteSpace(s)) { t.StartPlace = s; changed = true; }
                }
                if (string.IsNullOrWhiteSpace(t.EndPlace) && t.EndLat.HasValue && t.EndLon.HasValue)
                {
                    var e = await PlaceLookupService.ResolveFriendlyPlaceAsync(t.EndLat.Value, t.EndLon.Value, zones, true, savedPlaces);
                    if (!string.IsNullOrWhiteSpace(e)) { t.EndPlace = e; changed = true; }
                }
                if (changed)
                {
                    await _state.Database.SaveTripAsync(t);
                    anyUpdated = true;
                }
            }
            if (anyUpdated)
                MainThread.BeginInvokeOnMainThread(RenderTrips);
        }
        catch { }
        finally { _backfillRunning = false; }
    }

    private void RenderParkedCard()
    {
        if (_parked == null || _recorder.Current.IsRecording)
        {
            ParkedCard.IsVisible = false;
            return;
        }
        ParkedCard.IsVisible = true;
        var vName = _vehicleNames.GetValueOrDefault(_parked.VehicleId, "Vehicle");
        ParkedTitleLabel.Text = string.IsNullOrWhiteSpace(_parked.PlaceLabel)
            ? $"{vName} ({_parked.Lat:0.####}, {_parked.Lon:0.####})"
            : $"{vName} · {_parked.PlaceLabel}";
        ParkedMetaLabel.Text = $"Parked {TripAnalyticsService.FormatTimeAgo(_parked.ParkedAtUtc)} · {_parked.ParkedAtUtc.ToLocalTime():dd MMM, HH:mm}";
    }

    private void RenderLiveState(LiveTripSnapshot snap)
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var dUnit = _state.Settings.DistanceUnit;
        var dLabel = UnitConverter.DistanceLabel(dUnit);
        var isRec = snap.IsRecording;

        RecordToggleBtn.Text = isRec ? "Stop Drive" : "Start Drive";
        RecordToggleBtn.BackgroundColor = isRec ? Color.FromArgb("#DC2626") : (isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E"));
        RecordToggleBtn.TextColor = isRec ? Colors.White : (isDark ? Color.FromArgb("#041E1D") : Colors.White);

        LiveStatsGrid.IsVisible = isRec;
        LiveMapBox.IsVisible = isRec;
        if (isRec)
        {
            ParkedCard.IsVisible = false;
            LiveStatusLabel.Text = $"Recording · {snap.VehicleName}";
            LiveSubLabel.Text = snap.Source == "AutoBT" ? "Started via vehicle Bluetooth" : "GPS recording active (works in background)";
            var spd = dUnit == DistanceUnit.Miles ? snap.SpeedKmh * 0.621371 : snap.SpeedKmh;
            LiveSpeedLabel.Text = $"{spd:0}";
            LiveDistLabel.Text = $"{UnitConverter.FromKm(snap.DistanceKm, dUnit):0.00}";
            LiveDistUnitLabel.Text = dLabel;
            LiveTimeLabel.Text = TripAnalyticsService.FormatDuration((DateTime.UtcNow - snap.StartedAtUtc).TotalSeconds);
            LiveGpsLabel.Text = snap.AccuracyM > 0 ? $"GPS ±{snap.AccuracyM:0}m" : "GPS searching…";

            if (!_liveMapLoaded)
            {
                _liveMapLoaded = true;
                LiveMapWebView.Source = new HtmlWebViewSource { Html = TripAnalyticsService.BuildLiveMapHtml(isDark) };
            }
            if (snap.Points.Count > 0)
            {
                var step = Math.Max(1, snap.Points.Count / 150);
                var coords = new List<double[]>();
                for (int i = 0; i < snap.Points.Count; i += step)
                    coords.Add([Math.Round(snap.Points[i].Lat, 5), Math.Round(snap.Points[i].Lon, 5)]);
                coords.Add([Math.Round(snap.Points[^1].Lat, 5), Math.Round(snap.Points[^1].Lon, 5)]);
                var js = $"if (window.setLiveTrack) window.setLiveTrack({JsonSerializer.Serialize(coords)});";
                _ = LiveMapWebView.EvaluateJavaScriptAsync(js);
            }
        }
        else
        {
            _liveMapLoaded = false;
            LiveStatusLabel.Text = "Ready to Record";
            LiveSubLabel.Text = _activeVehicle?.AutoRecordOnBluetooth == true
                ? $"Auto-record on: {_activeVehicle.BluetoothDeviceName}"
                : "Tap Start Drive or enable Bluetooth auto-record in My Garage";
            RenderParkedCard();
        }
    }

    private void RenderTrips()
    {
        TripsListStack.Children.Clear();
        var filtered = TripAnalyticsService.SearchTrips(_allTrips, SearchEntry.Text);
        var dUnit = _state.Settings.DistanceUnit;
        var dLabel = UnitConverter.DistanceLabel(dUnit);
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var muted = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var chipBg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#E2E8F0");
        var accent = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");

        TripCountLabel.Text = filtered.Count == 0
            ? "No trips yet"
            : $"{filtered.Count} trip(s) · {UnitConverter.FromKm(filtered.Sum(t => t.DistanceKm), dUnit):N1} {dLabel}";

        if (filtered.Count == 0)
        {
            TripsListStack.Children.Add(new Border
            {
                Style = (Style)Application.Current!.Resources["Card"],
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label { Text = "No recorded trips yet", FontFamily = "OpenSansSemibold", HorizontalTextAlignment = TextAlignment.Center },
                        new Label { Text = "Tap Start Drive above, import a GPX file, or tap + to log a trip manually.", FontSize = 12, TextColor = muted, HorizontalTextAlignment = TextAlignment.Center }
                    }
                }
            });
            return;
        }

        foreach (var t in filtered.Take(100))
        {
            var card = new Border { Style = (Style)Application.Current!.Resources["Card"], Padding = new Thickness(12, 10) };
            var stack = new VerticalStackLayout { Spacing = 4 };

            var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var titleText = t.Title;
            top.Add(new Label { Text = titleText, FontFamily = "OpenSansSemibold", FontSize = 14.5, LineBreakMode = LineBreakMode.TailTruncation }, 0, 0);
            top.Add(new Label { Text = $"{UnitConverter.FromKm(t.DistanceKm, dUnit):0.#} {dLabel}", FontFamily = "OpenSansSemibold", FontSize = 14, TextColor = accent }, 1, 0);
            stack.Add(top);

            var route = string.Join(" → ", new[] { t.StartPlace, t.EndPlace }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!string.IsNullOrWhiteSpace(route) && !string.Equals(route, titleText, StringComparison.OrdinalIgnoreCase))
                stack.Add(new Label { Text = route, FontSize = 12, TextColor = muted, LineBreakMode = LineBreakMode.TailTruncation });

            var metaParts = new List<string> { t.StartedAtUtc.ToLocalTime().ToString("dd MMM, HH:mm") };
            var driveSec = t.MovingSeconds + t.IdleSeconds;
            if (t.ParkedOffSeconds >= 60 && driveSec > 0)
            {
                metaParts.Add($"Drive {TripAnalyticsService.FormatDuration(driveSec)}");
                metaParts.Add($"{TripAnalyticsService.FormatDuration(t.ParkedOffSeconds)} off");
            }
            else if (t.TotalSeconds > 0)
            {
                metaParts.Add(TripAnalyticsService.FormatDuration(t.TotalSeconds));
            }
            if (t.AvgSpeedKmh > 0) metaParts.Add($"Avg {t.AvgSpeedKmh:0} km/h");
            if (t.MaxSpeedKmh > 0) metaParts.Add($"Max {t.MaxSpeedKmh:0} km/h");
            if (_showAllVehicles && _vehicleNames.TryGetValue(t.VehicleId, out var vn)) metaParts.Add(vn);
            stack.Add(new Label { Text = string.Join(" · ", metaParts), FontSize = 11, TextColor = muted });

            var chips = new HorizontalStackLayout { Spacing = 6, Margin = new Thickness(0, 2, 0, 0) };
            if (t.IsPassenger)
                chips.Add(MakeChip("Passenger", Color.FromArgb("#7C3AED"), Colors.White));
            if (t.RecordedViaGps)
                chips.Add(MakeChip(t.Source == "AutoBT" ? "Auto BT" : (t.Source == "GPX" ? "GPX" : "GPS"), chipBg, isDark ? Colors.White : Color.FromArgb("#0F172A")));
            if (t.LegCount > 1)
                chips.Add(MakeChip($"{t.LegCount} legs · {Math.Max(1, t.StopCount)} stop{(Math.Max(1, t.StopCount) == 1 ? "" : "s")}", Color.FromArgb("#0D9488"), Colors.White));
            if (!string.IsNullOrWhiteSpace(t.Category))
                chips.Add(MakeChip(t.Category, chipBg, isDark ? Colors.White : Color.FromArgb("#0F172A")));
            foreach (var tag in (t.Tags ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3))
                chips.Add(MakeChip(tag, chipBg, isDark ? Colors.White : Color.FromArgb("#0F172A")));
            if (chips.Children.Count > 0) stack.Add(chips);

            card.Content = stack;
            var tripId = t.Id;
            card.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(async () => await Shell.Current.GoToAsync($"{nameof(TripDetailPage)}?id={Uri.EscapeDataString(tripId)}"))
            });
            TripsListStack.Children.Add(card);
        }
    }

    private static Border MakeChip(string text, Color bg, Color fg) => new()
    {
        BackgroundColor = bg,
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        StrokeThickness = 0,
        Padding = new Thickness(7, 2),
        Content = new Label { Text = text, FontSize = 10, FontFamily = "OpenSansSemibold", TextColor = fg }
    };

    private async void OnRecordToggleClicked(object? sender, EventArgs e)
    {
        if (_recorder.Current.IsRecording)
        {
            _recorder.StopRecording(isManual: true);
            return;
        }

        var status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
        {
            await DisplayAlertAsync("Location Needed", "Allow location access to record your trip route, distance, and speed.", "OK");
            return;
        }

#if ANDROID
        if (!Platforms.Android.TripRecordingService.IsLocationEnabled(Platform.AppContext))
        {
            var openLoc = await DisplayAlertAsync(
                "Turn on Location",
                "Turn on Location to start a trip.",
                "Turn On",
                "Cancel");
            if (openLoc)
                Platforms.Android.TripRecordingService.OpenLocationSettings(Platform.AppContext);
            return;
        }
#endif

        try { await Permissions.RequestAsync<Permissions.PostNotifications>(); } catch { }

        var v = await _state.EnsureActiveVehicleAsync();
        var standstill = v.AutoStopStandstillMinutes > 0 ? v.AutoStopStandstillMinutes : _state.Settings.TripStandstillMinutes;
        _recorder.StartRecording(v.Id, v.Name, "Manual", standstill);
    }

    private async void OnAddManualTripClicked(object? sender, EventArgs e)
    {
        var choice = await DisplayActionSheetAsync("New Trip", "Cancel", null, "Start GPS Drive", "Log Trip Manually");
        if (choice == "Start GPS Drive")
        {
            OnRecordToggleClicked(sender, e);
            return;
        }
        if (choice != "Log Trip Manually") return;

        var startPlace = await DisplayPromptAsync("Start Place", "e.g. Wada or Home:", "Next", "Cancel", maxLength: 60);
        if (startPlace == null) return;
        var endPlace = await DisplayPromptAsync("End Place", "e.g. Mumbai or Office:", "Next", "Cancel", maxLength: 60);
        if (endPlace == null) return;
        if (string.IsNullOrWhiteSpace(startPlace) && string.IsNullOrWhiteSpace(endPlace)) return;
        var distText = await DisplayPromptAsync("Distance", $"Enter distance ({UnitConverter.DistanceLabel(_state.Settings.DistanceUnit)}):", "Save", "Cancel", keyboard: Keyboard.Numeric);
        var distVal = NumberParser.ParseFlexibleDouble(distText);
        if (distVal is null or <= 0) return;

        var v = await _state.EnsureActiveVehicleAsync();
        var distKm = UnitConverter.ToKm(distVal.Value, _state.Settings.DistanceUnit);
        var odo = await _state.Database.GetLatestOdometerKmAsync(v);
        var trip = new TripEntry
        {
            VehicleId = v.Id,
            StartPlace = startPlace.Trim(),
            EndPlace = endPlace.Trim(),
            Category = "Personal",
            StartedAtUtc = DateTime.UtcNow,
            EndedAtUtc = DateTime.UtcNow,
            StartOdometerKm = odo > 0 ? odo : null,
            EndOdometerKm = odo > 0 ? odo + distKm : null,
            DistanceKm = Math.Round(distKm, 2),
            Source = "Manual"
        };
        await _state.Database.SaveTripAsync(trip);
        _state.NotifyDataChanged();
    }

    private async void OnOpenParkedMapsClicked(object? sender, EventArgs e)
    {
        if (_parked == null) return;
        var url = TripAnalyticsService.BuildGoogleMapsUrl(_parked.Lat, _parked.Lon, _parked.PlaceLabel);
        await Launcher.Default.OpenAsync(new Uri(url));
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => RenderTrips();

    private async void OnToggleScopeClicked(object? sender, EventArgs e)
    {
        _showAllVehicles = !_showAllVehicles;
        await LoadAsync();
    }

    private async void OnInsightsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(TripInsightsPage));

    private async void OnTripSettingsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(TripSettingsPage));

    private async void OnImportGpxClicked(object? sender, EventArgs e)
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select GPX file" });
            if (picked == null) return;
            await using var stream = await picked.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var xml = await reader.ReadToEndAsync();
            var v = await _state.EnsureActiveVehicleAsync();
            var (trip, pts) = GpxService.ImportGpx(xml, v.Id);
            await _state.Database.SaveTripAsync(trip);
            await _state.Database.SaveTripTrackAsync(trip.Id, v.Id, pts);
            _state.NotifyDataChanged();
            await DisplayAlertAsync("GPX Imported", $"Imported '{trip.Title}' ({trip.DistanceKm:0.##} km, {pts.Count} points).", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Import Failed", ex.Message, "OK");
        }
    }
}
