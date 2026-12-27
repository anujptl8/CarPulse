using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(TripId), "id")]
public partial class TripDetailPage : ContentPage
{
    private readonly AppStateService _state;
    private TripEntry? _trip;
    private List<TripPoint> _points = [];
    private List<TripPoint> _displayPoints = [];
    private List<Vehicle> _vehicles = [];
    private List<PrivacyZone> _privacyZones = [];
    private List<TripStop> _currentStops = [];
    private TripProfileDrawable _speedDrawable = new();
    private TripProfileDrawable _elevDrawable = new();
    private bool _loaded;

    public string TripId { get; set; } = string.Empty;

    public TripDetailPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded) return;
        _loaded = true;

        _vehicles = await _state.Database.GetVehiclesAsync(includeArchived: true);
        VehiclePicker.ItemsSource = _vehicles.Select(v => v.Name).ToList();
        _privacyZones = await _state.Database.GetPrivacyZonesAsync();

        var all = await _state.Database.GetAllTripsAsync();
        _trip = all.FirstOrDefault(t => t.Id == TripId);
        if (_trip == null)
        {
            await DisplayAlertAsync("Not Found", "Trip was removed.", "OK");
            await Shell.Current.GoToAsync("..");
            return;
        }

        _points = TripAnalyticsService.CleanPoints(await _state.Database.GetTripTrackAsync(_trip.Id));
        _displayPoints = _state.Settings.TripHidePrivacyZonesInApp
            ? TripAnalyticsService.FilterPointsOutsidePrivacyZones(_points, _privacyZones)
            : _points;

        PopulateUi();
    }

    private void PopulateUi()
    {
        if (_trip == null) return;
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var dUnit = _state.Settings.DistanceUnit;
        var dLabel = UnitConverter.DistanceLabel(dUnit);
        var prevParked = _trip.ParkedOffSeconds;
        var metrics = TripAnalyticsService.AnalyzeTrack(_displayPoints, stopThresholdMinutes: _trip.LegCount > 1 ? 2 : 15);
        _currentStops = metrics.Stops;
        if (_displayPoints.Count >= 2 && _trip.RecordedViaGps)
        {
            TripAnalyticsService.ApplyMetricsToTrip(_trip, metrics);
            if (prevParked > _trip.ParkedOffSeconds)
                _trip.ParkedOffSeconds = prevParked;
        }

        var driveSec = _trip.MovingSeconds + _trip.IdleSeconds;
        if (driveSec <= 0 && _trip.TotalSeconds > 0)
            driveSec = Math.Max(0, _trip.TotalSeconds - _trip.ParkedOffSeconds);

        DistLabel.Text = $"{UnitConverter.FromKm(_trip.DistanceKm, dUnit):0.##} {dLabel}";
        TimeLabel.Text = driveSec > 0 ? TripAnalyticsService.FormatDuration(driveSec) : "—";
        FluidityLabel.Text = _trip.FluidityScore > 0 ? $"{_trip.FluidityScore}/100" : "—";

        var movText = _trip.MovingSeconds > 0 ? TripAnalyticsService.FormatDuration(_trip.MovingSeconds) : "0s";
        var idleText = TripAnalyticsService.FormatDuration(_trip.IdleSeconds);
        MoveIdleLabel.Text = (_trip.MovingSeconds > 0 || _trip.IdleSeconds > 0) ? $"{movText} / {idleText}" : "—";
        EngineOffLabel.Text = _trip.ParkedOffSeconds >= 1 ? TripAnalyticsService.FormatDuration(_trip.ParkedOffSeconds) : "—";
        IdlePctLabel.Text = driveSec > 0 ? $"{(_trip.IdleSeconds / driveSec) * 100.0:0}%" : "—";

        var spdFactor = dUnit == DistanceUnit.Miles ? 0.621371 : 1.0;
        var spdUnit = dUnit == DistanceUnit.Miles ? "mph" : "km/h";
        SpeedAvgLabel.Text = $"{_trip.AvgSpeedKmh * spdFactor:0.#} / ≈{_trip.CruisingSpeedKmh * spdFactor:0} {spdUnit}";
        SpeedMaxLabel.Text = $"{_trip.MaxSpeedKmh * spdFactor:0.#} {spdUnit}";
        EventsLabel.Text = $"{_trip.HardBrakes}B / {_trip.HardAccels}A";

        var extra = new List<string>();
        if (_trip.ParkedOffSeconds >= 1 && _trip.TotalSeconds > 0) extra.Add($"Total span: {TripAnalyticsService.FormatDuration(_trip.TotalSeconds)}");
        if (_trip.ElevationGainM > 0 || _trip.ElevationLossM > 0) extra.Add($"Elev: +{_trip.ElevationGainM:0}m / -{_trip.ElevationLossM:0}m");
        if (_trip.EstimatedFuelCost is > 0) extra.Add($"Est. fuel: {_state.Settings.CurrencySymbol}{_trip.EstimatedFuelCost.Value:0}");
        ElevIdleLabel.Text = string.Join(" · ", extra);

        // Map
        if (_displayPoints.Count > 0)
        {
            MapCard.IsVisible = true;
            RouteMapWebView.Source = new HtmlWebViewSource
            {
                Html = TripAnalyticsService.BuildTripMapHtml(_displayPoints, metrics.Stops, metrics.Events, isDark)
            };
        }
        else
        {
            MapCard.IsVisible = false;
        }

        // Charts
        if (_displayPoints.Count >= 2)
        {
            ChartsCard.IsVisible = true;
            _speedDrawable = new TripProfileDrawable
            {
                Values = _displayPoints.Select(p => p.SpeedKmh * spdFactor).ToList(),
                Events = metrics.Events,
                LineColor = Color.FromArgb("#00D4B6"),
                UnitLabel = spdUnit,
                IsDark = isDark
            };
            SpeedChartView.Drawable = _speedDrawable;

            _elevDrawable = new TripProfileDrawable
            {
                Values = _displayPoints.Select(p => p.AltitudeM ?? 0).ToList(),
                LineColor = Color.FromArgb("#F59E0B"),
                UnitLabel = "m",
                IsDark = isDark
            };
            ElevChartView.Drawable = _elevDrawable;

            BandsCard.IsVisible = true;
            BandsChartView.Drawable = new SpeedBandsDrawable { Bands = metrics.SpeedBands, IsDark = isDark };
        }

        // Stops Timeline
        StopsStack.Children.Clear();
        TimelineCard.IsVisible = true;
        SplitBtn.IsVisible = _trip.RecordedViaGps && _currentStops.Count > 0 && _points.Count >= 4;
        var startLbl = string.IsNullOrWhiteSpace(_trip.StartPlace) ? "Start" : _trip.StartPlace;
        StopsStack.Children.Add(new Label { Text = $"● {_trip.StartedAtUtc.ToLocalTime():HH:mm}  {startLbl}", FontSize = 12.5 });
        foreach (var s in metrics.Stops)
        {
            var icon = s.IsGapStop ? "⏻" : "⏸";
            var color = s.IsGapStop
                ? (isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569"))
                : (isDark ? Color.FromArgb("#FBBF24") : Color.FromArgb("#B45309"));
            StopsStack.Children.Add(new Label
            {
                Text = $"{icon} {s.ArrivedAtUtc.ToLocalTime():HH:mm}–{s.DepartedAtUtc.ToLocalTime():HH:mm}  {s.Label}",
                FontSize = 12,
                TextColor = color
            });
        }
        if (_trip.EndedAtUtc.HasValue)
        {
            var endLbl = string.IsNullOrWhiteSpace(_trip.EndPlace) ? "Finish" : _trip.EndPlace;
            StopsStack.Children.Add(new Label { Text = $"■ {_trip.EndedAtUtc.Value.ToLocalTime():HH:mm}  {endLbl}", FontSize = 12.5 });
        }

        // Edit form
        StartPlaceEntry.Text = _trip.StartPlace;
        EndPlaceEntry.Text = _trip.EndPlace;
        var vIdx = _vehicles.FindIndex(v => v.Id == _trip.VehicleId);
        if (vIdx >= 0) VehiclePicker.SelectedIndex = vIdx;
        var cats = CategoryPicker.ItemsSource as IList<string> ?? [];
        var cIdx = -1;
        for (int i = 0; i < cats.Count; i++)
            if (string.Equals(cats[i], _trip.Category, StringComparison.OrdinalIgnoreCase)) { cIdx = i; break; }
        CategoryPicker.SelectedIndex = cIdx >= 0 ? cIdx : 0;
        TagsEntry.Text = _trip.Tags;
        PassengerSwitch.IsToggled = _trip.IsPassenger;
        NotesEditor.Text = _trip.Notes;
    }

    private void OnSpeedChartInteract(object? sender, TouchEventArgs e) => HandleChartTouch(SpeedChartView.Width, e);
    private void OnElevChartInteract(object? sender, TouchEventArgs e) => HandleChartTouch(ElevChartView.Width, e);

    private void HandleChartTouch(double viewWidth, TouchEventArgs e)
    {
        if (_displayPoints.Count < 2 || viewWidth <= 40 || e.Touches.Length == 0) return;
        var x = e.Touches[0].X;
        var frac = Math.Clamp((x - 36.0) / Math.Max(10.0, viewWidth - 48.0), 0.0, 1.0);
        var idx = (int)Math.Round(frac * (_displayPoints.Count - 1));
        HighlightIndex(idx);
    }

    private void HighlightIndex(int idx)
    {
        if (idx < 0 || idx >= _displayPoints.Count) return;
        _speedDrawable.SelectedIndex = idx;
        _elevDrawable.SelectedIndex = idx;
        SpeedChartView.Invalidate();
        ElevChartView.Invalidate();
        var p = _displayPoints[idx];
        var elev = p.AltitudeM.HasValue ? $" · {p.AltitudeM.Value:0} m" : string.Empty;
        ScrubInfoLabel.Text = $"{p.TimestampUtc.ToLocalTime():HH:mm:ss} · {p.SpeedKmh:0.#} km/h{elev}";
        _ = RouteMapWebView.EvaluateJavaScriptAsync($"if (window.highlightPoint) window.highlightPoint({idx});");
    }

    private void OnMapNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (e.Url.StartsWith("carpulse://point?idx=", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;
            var raw = e.Url["carpulse://point?idx=".Length..];
            if (int.TryParse(raw, out var idx))
                HighlightIndex(idx);
        }
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_trip == null) return;
        _trip.StartPlace = StartPlaceEntry.Text?.Trim() ?? string.Empty;
        _trip.EndPlace = EndPlaceEntry.Text?.Trim() ?? string.Empty;
        if (VehiclePicker.SelectedIndex >= 0 && VehiclePicker.SelectedIndex < _vehicles.Count)
            _trip.VehicleId = _vehicles[VehiclePicker.SelectedIndex].Id;
        _trip.Category = CategoryPicker.SelectedItem?.ToString() ?? "Personal";
        _trip.Tags = TagsEntry.Text?.Trim() ?? string.Empty;
        _trip.IsPassenger = PassengerSwitch.IsToggled;
        _trip.Notes = NotesEditor.Text?.Trim() ?? string.Empty;
        await _state.Database.SaveTripAsync(_trip);
        _state.NotifyDataChanged();
        await DisplayAlertAsync("Saved", "Trip details updated.", "OK");
    }

    private async void OnRefreshPlacesClicked(object? sender, EventArgs e)
    {
        if (_trip == null) return;
        var sLat = _trip.StartLat ?? (_points.Count > 0 ? _points[0].Lat : null);
        var sLon = _trip.StartLon ?? (_points.Count > 0 ? _points[0].Lon : null);
        var eLat = _trip.EndLat ?? (_points.Count > 0 ? _points[^1].Lat : null);
        var eLon = _trip.EndLon ?? (_points.Count > 0 ? _points[^1].Lon : null);
        if (!sLat.HasValue || !sLon.HasValue)
        {
            await DisplayAlertAsync("No Coordinates", "This trip has no GPS coordinates to look up.", "OK");
            return;
        }

        RefreshPlacesBtn.IsEnabled = false;
        RefreshPlacesBtn.Text = "Looking up…";
        try
        {
            var savedPlaces = await _state.Database.GetSavedPlacesAsync();
            var start = await PlaceLookupService.ResolveFriendlyPlaceAsync(sLat.Value, sLon.Value, _privacyZones, true, savedPlaces);
            var end = eLat.HasValue && eLon.HasValue
                ? await PlaceLookupService.ResolveFriendlyPlaceAsync(eLat.Value, eLon.Value, _privacyZones, true, savedPlaces)
                : string.Empty;

            if (!string.IsNullOrWhiteSpace(start)) { _trip.StartPlace = start; StartPlaceEntry.Text = start; }
            if (!string.IsNullOrWhiteSpace(end)) { _trip.EndPlace = end; EndPlaceEntry.Text = end; }
            await _state.Database.SaveTripAsync(_trip);
            _state.NotifyDataChanged();
            await DisplayAlertAsync("Places Updated", $"Start: {_trip.StartPlace}\nEnd: {_trip.EndPlace}", "OK");
        }
        finally
        {
            RefreshPlacesBtn.Text = "Re-lookup Places";
            RefreshPlacesBtn.IsEnabled = true;
        }
    }

    private async void OnSaveNamedPlaceClicked(object? sender, EventArgs e)
    {
        if (_trip == null) return;
        var which = await DisplayActionSheetAsync("Save as Named Place", "Cancel", null, "Start Location", "End Location");
        if (which != "Start Location" && which != "End Location") return;

        double? lat = which == "Start Location"
            ? (_trip.StartLat ?? (_points.Count > 0 ? _points[0].Lat : null))
            : (_trip.EndLat ?? (_points.Count > 0 ? _points[^1].Lat : null));
        double? lon = which == "Start Location"
            ? (_trip.StartLon ?? (_points.Count > 0 ? _points[0].Lon : null))
            : (_trip.EndLon ?? (_points.Count > 0 ? _points[^1].Lon : null));
        if (!lat.HasValue || !lon.HasValue)
        {
            await DisplayAlertAsync("No Coordinates", "This location has no GPS coordinates.", "OK");
            return;
        }

        var suggested = which == "Start Location" ? _trip.StartPlace : _trip.EndPlace;
        var name = await DisplayPromptAsync("Named Place", "e.g. Viveknagar or Khandeshwari Naka:", "Save", "Cancel", initialValue: suggested, maxLength: 50);
        if (string.IsNullOrWhiteSpace(name)) return;

        await _state.Database.SavePlaceAsync(new SavedPlace { Name = name.Trim(), Lat = lat.Value, Lon = lon.Value, RadiusMeters = 150 });
        if (which == "Start Location") { _trip.StartPlace = name.Trim(); StartPlaceEntry.Text = name.Trim(); }
        else { _trip.EndPlace = name.Trim(); EndPlaceEntry.Text = name.Trim(); }
        await _state.Database.SaveTripAsync(_trip);
        _state.NotifyDataChanged();
        await DisplayAlertAsync("Saved", $"Future drives near here will be labeled '{name.Trim()}'.", "OK");
    }

    private async void OnSplitAtStopClicked(object? sender, EventArgs e)
    {
        if (_trip == null || _currentStops.Count == 0 || _points.Count < 4) return;
        var labels = _currentStops.Select(s => $"{s.ArrivedAtUtc.ToLocalTime():HH:mm}–{s.DepartedAtUtc.ToLocalTime():HH:mm} ({s.Label})").ToArray();
        var picked = await DisplayActionSheetAsync("Split Trip at Stop", "Cancel", null, labels);
        if (string.IsNullOrWhiteSpace(picked) || picked == "Cancel") return;
        var idx = Array.IndexOf(labels, picked);
        if (idx < 0 || idx >= _currentStops.Count) return;

        var (firstPts, secondPts) = TripAnalyticsService.SplitTrackAtStop(_points, _currentStops[idx]);
        if (firstPts.Count < 2 || secondPts.Count < 2)
        {
            await DisplayAlertAsync("Cannot Split", "Not enough GPS points on both sides of that stop.", "OK");
            return;
        }

        var m1 = TripAnalyticsService.AnalyzeTrack(firstPts, stopThresholdMinutes: 15);
        var m2 = TripAnalyticsService.AnalyzeTrack(secondPts, stopThresholdMinutes: 15);

        _trip.EndedAtUtc = firstPts[^1].TimestampUtc;
        _trip.EndLat = firstPts[^1].Lat;
        _trip.EndLon = firstPts[^1].Lon;
        _trip.LegCount = 1;
        _trip.LastLegDistanceKm = m1.DistanceKm;
        TripAnalyticsService.ApplyMetricsToTrip(_trip, m1);

        var secondTrip = new TripEntry
        {
            VehicleId = _trip.VehicleId,
            Category = _trip.Category,
            Tags = _trip.Tags,
            IsPassenger = _trip.IsPassenger,
            StartedAtUtc = secondPts[0].TimestampUtc,
            EndedAtUtc = secondPts[^1].TimestampUtc,
            StartLat = secondPts[0].Lat,
            StartLon = secondPts[0].Lon,
            EndLat = secondPts[^1].Lat,
            EndLon = secondPts[^1].Lon,
            EndPlace = _trip.EndPlace,
            LegCount = 1,
            LastLegDistanceKm = m2.DistanceKm,
            RecordedViaGps = true,
            Source = _trip.Source
        };
        TripAnalyticsService.ApplyMetricsToTrip(secondTrip, m2);

        await _state.Database.SaveTripAsync(_trip);
        await _state.Database.SaveTripTrackAsync(_trip.Id, _trip.VehicleId, firstPts);
        await _state.Database.SaveTripAsync(secondTrip);
        await _state.Database.SaveTripTrackAsync(secondTrip.Id, secondTrip.VehicleId, secondPts);
        _state.NotifyDataChanged();
        await DisplayAlertAsync("Split Complete", "Trip was split into two separate entries.", "OK");
        await Shell.Current.GoToAsync("..");
    }

    private async void OnExportGpxClicked(object? sender, EventArgs e)
    {
        if (_trip == null) return;
        if (_points.Count == 0)
        {
            await DisplayAlertAsync("No GPS Track", "Manual trips without GPS points cannot be exported as GPX.", "OK");
            return;
        }
        var gpx = GpxService.ExportGpx(_trip, _points, _privacyZones);
        var file = Path.Combine(FileSystem.CacheDirectory, $"trip_{_trip.StartedAtUtc:yyyyMMdd_HHmm}.gpx");
        await File.WriteAllTextAsync(file, gpx);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "Export GPX (private places removed)",
            File = new ShareFile(file)
        });
    }

    private async void OnOpenMapsClicked(object? sender, EventArgs e)
    {
        if (_trip == null) return;
        var lat = _trip.EndLat ?? _trip.StartLat;
        var lon = _trip.EndLon ?? _trip.StartLon;
        if (!lat.HasValue || !lon.HasValue)
        {
            await DisplayAlertAsync("No Location", "This trip has no GPS coordinates saved.", "OK");
            return;
        }
        await Launcher.Default.OpenAsync(new Uri(TripAnalyticsService.BuildGoogleMapsUrl(lat.Value, lon.Value, _trip.EndPlace)));
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (_trip == null) return;
        var ok = await DisplayAlertAsync("Delete Trip", "Delete this trip and its GPS track permanently?", "Delete", "Cancel");
        if (!ok) return;
        await _state.Database.DeleteTripAsync(_trip.Id);
        _state.NotifyDataChanged();
        await Shell.Current.GoToAsync("..");
    }
}
