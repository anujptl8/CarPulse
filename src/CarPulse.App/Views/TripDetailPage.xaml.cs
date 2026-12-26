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
        var metrics = TripAnalyticsService.AnalyzeTrack(_displayPoints);

        DistLabel.Text = $"{UnitConverter.FromKm(_trip.DistanceKm, dUnit):0.##} {dLabel}";
        var tot = _trip.TotalSeconds > 0 ? TripAnalyticsService.FormatDuration(_trip.TotalSeconds) : "—";
        var mov = _trip.MovingSeconds > 0 ? TripAnalyticsService.FormatDuration(_trip.MovingSeconds) : "—";
        TimeLabel.Text = $"{tot} / {mov}";
        FluidityLabel.Text = _trip.FluidityScore > 0 ? $"{_trip.FluidityScore}/100" : "—";

        var spdFactor = dUnit == DistanceUnit.Miles ? 0.621371 : 1.0;
        var spdUnit = dUnit == DistanceUnit.Miles ? "mph" : "km/h";
        SpeedAvgLabel.Text = $"{_trip.AvgSpeedKmh * spdFactor:0.#} / ≈{_trip.CruisingSpeedKmh * spdFactor:0} {spdUnit}";
        SpeedMaxLabel.Text = $"{_trip.MaxSpeedKmh * spdFactor:0.#} {spdUnit}";
        EventsLabel.Text = $"{_trip.HardBrakes}B / {_trip.HardAccels}A";

        var extra = new List<string>();
        if (_trip.IdleSeconds > 0) extra.Add($"Idle: {TripAnalyticsService.FormatDuration(_trip.IdleSeconds)}");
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
        var startLbl = string.IsNullOrWhiteSpace(_trip.StartPlace) ? "Start" : _trip.StartPlace;
        StopsStack.Children.Add(new Label { Text = $"● {_trip.StartedAtUtc.ToLocalTime():HH:mm}  {startLbl}", FontSize = 12.5 });
        foreach (var s in metrics.Stops)
            StopsStack.Children.Add(new Label { Text = $"⏸ {s.ArrivedAtUtc.ToLocalTime():HH:mm}–{s.DepartedAtUtc.ToLocalTime():HH:mm}  {s.Label}", FontSize = 12 });
        if (_trip.EndedAtUtc.HasValue)
        {
            var endLbl = string.IsNullOrWhiteSpace(_trip.EndPlace) ? "Finish" : _trip.EndPlace;
            StopsStack.Children.Add(new Label { Text = $"■ {_trip.EndedAtUtc.Value.ToLocalTime():HH:mm}  {endLbl}", FontSize = 12.5 });
        }

        // Edit form
        TitleEntry.Text = _trip.Title;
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
        _trip.Title = TitleEntry.Text?.Trim() ?? _trip.Title;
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
