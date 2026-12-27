using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class TripInsightsPage : ContentPage
{
    private readonly AppStateService _state;
    private int _periodMode = 1; // 0=Week, 1=Month, 2=Year, 3=All
    private int _offset; // 0 = current, -1 = previous
    private bool _allVehicles;
    private Vehicle? _activeVehicle;

    public TripInsightsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _activeVehicle = await _state.EnsureActiveVehicleAsync();
        await LoadAsync();
    }

    private (DateTime StartUtc, DateTime EndUtc, string Label, DateTime CalMonth) ComputeWindow()
    {
        var today = DateTime.Today;
        if (_periodMode == 0)
        {
            var start = today.AddDays(-(int)today.DayOfWeek + _offset * 7);
            var end = start.AddDays(7);
            return (start.ToUniversalTime(), end.ToUniversalTime(), $"{start:dd MMM} – {end.AddDays(-1):dd MMM}", new DateTime(start.Year, start.Month, 1));
        }
        if (_periodMode == 1)
        {
            var start = new DateTime(today.Year, today.Month, 1).AddMonths(_offset);
            var end = start.AddMonths(1);
            return (start.ToUniversalTime(), end.ToUniversalTime(), start.ToString("MMMM yyyy"), start);
        }
        if (_periodMode == 2)
        {
            var start = new DateTime(today.Year + _offset, 1, 1);
            var end = start.AddYears(1);
            return (start.ToUniversalTime(), end.ToUniversalTime(), start.Year.ToString(), new DateTime(start.Year, today.Month, 1));
        }
        return (DateTime.SpecifyKind(new DateTime(2000, 1, 1), DateTimeKind.Utc), DateTime.UtcNow.AddYears(1), "All Time", new DateTime(today.Year, today.Month, 1));
    }

    private async Task LoadAsync()
    {
        _activeVehicle ??= await _state.EnsureActiveVehicleAsync();
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#E2E8F0");
        var idleFg = isDark ? Color.FromArgb("#E2E8F0") : Color.FromArgb("#0F172A");
        foreach (var (b, idx) in new[] { (BtnWeek, 0), (BtnMonth, 1), (BtnYear, 2), (BtnAll, 3) })
        {
            b.BackgroundColor = _periodMode == idx ? activeBg : idleBg;
            b.TextColor = _periodMode == idx ? activeFg : idleFg;
        }

        VehicleFilterBtn.Text = _allVehicles ? "All Vehicles" : _activeVehicle.Name;
        var (startUtc, endUtc, label, calMonth) = ComputeWindow();
        PeriodLabel.Text = label;

        var trips = _allVehicles
            ? await _state.Database.GetAllTripsAsync()
            : await _state.Database.GetTripsAsync(_activeVehicle.Id);

        var insights = TripAnalyticsService.ComputePeriodInsights(trips, startUtc, endUtc, PassengerToggle.IsToggled);
        var dUnit = _state.Settings.DistanceUnit;
        var dLabel = UnitConverter.DistanceLabel(dUnit);
        var spdFactor = dUnit == DistanceUnit.Miles ? 0.621371 : 1.0;
        var spdUnit = dUnit == DistanceUnit.Miles ? "mph" : "km/h";

        TotalDistLabel.Text = $"{UnitConverter.FromKm(insights.TotalDistanceKm, dUnit):N1} {dLabel}";
        TripCountLabel.Text = insights.TripCount.ToString();
        FluidityLabel.Text = insights.AvgFluidityScore > 0 ? $"{insights.AvgFluidityScore:0}/100" : "—";
        AvgCruiseLabel.Text = insights.TripCount > 0 ? $"{insights.WeightedAvgSpeedKmh * spdFactor:0.#} / ≈{insights.AvgCruisingSpeedKmh * spdFactor:0} {spdUnit}" : "—";
        TopSpeedLabel.Text = insights.TopSpeedKmh > 0 ? $"{insights.TopSpeedKmh * spdFactor:0.#} {spdUnit}" : "—";
        IdleTimeLabel.Text = insights.TripCount > 0
            ? $"{TripAnalyticsService.FormatDuration(insights.TotalIdleSeconds)} / {TripAnalyticsService.FormatDuration(insights.TotalMovingSeconds)}"
            : "—";

        LongestLabel.Text = insights.LongestTrip != null
            ? $"Longest drive: {insights.LongestTrip.Title} ({UnitConverter.FromKm(insights.LongestTrip.DistanceKm, dUnit):0.#} {dLabel})"
            : "No trips in this period.";
        BusiestLabel.Text = insights.BusiestDay.HasValue
            ? $"Busiest day: {insights.BusiestDay.Value:dd MMM yyyy} ({UnitConverter.FromKm(insights.BusiestDayKm, dUnit):0.#} {dLabel})"
            : string.Empty;
        EventsSummaryLabel.Text = $"Hard brakes: {insights.TotalHardBrakes} · Hard accels: {insights.TotalHardAccels}";
        var engineOnSec = insights.TotalMovingSeconds + insights.TotalIdleSeconds;
        if (engineOnSec > 0)
        {
            var idlePct = (insights.TotalIdleSeconds / engineOnSec) * 100.0;
            var parts = new List<string> { $"Idle share: {idlePct:0.#}% of engine-on drive" };
            if (insights.TotalParkedOffSeconds >= 1)
                parts.Add($"Engine off (parked): {TripAnalyticsService.FormatDuration(insights.TotalParkedOffSeconds)}");
            IdleOffSummaryLabel.Text = string.Join(" · ", parts);
            IdleOffSummaryLabel.IsVisible = true;
        }
        else
        {
            IdleOffSummaryLabel.IsVisible = false;
        }

        CalendarTitleLabel.Text = $"Driving Calendar · {calMonth:MMM yyyy}";
        CalendarView.Drawable = new TripCalendarDrawable { MonthLocal = calMonth, Days = insights.CalendarDays, IsDark = isDark };
        CalendarView.Invalidate();

        BandsView.Drawable = new SpeedBandsDrawable { Bands = insights.SpeedBands, IsDark = isDark };
        BandsView.Invalidate();

        // All roads driven map
        var periodTripIds = trips
            .Where(t => t.StartedAtUtc >= startUtc && t.StartedAtUtc < endUtc && (PassengerToggle.IsToggled || !t.IsPassenger))
            .Select(t => t.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var trackRows = await _state.Database.GetTripTracksForVehicleAsync(_allVehicles ? null : _activeVehicle.Id);
        var tracks = new List<IReadOnlyList<TripPoint>>();
        foreach (var row in trackRows.Where(r => periodTripIds.Contains(r.TripId)))
        {
            try
            {
                var pts = System.Text.Json.JsonSerializer.Deserialize<List<TripPoint>>(row.PointsJson);
                if (pts is { Count: >= 2 }) tracks.Add(pts);
            }
            catch { }
        }
        AllRoadsWebView.Source = new HtmlWebViewSource { Html = TripAnalyticsService.BuildAllRoadsMapHtml(tracks, isDark) };
    }

    private async void OnPeriodClicked(object? sender, EventArgs e)
    {
        if (sender is Button b && int.TryParse(b.CommandParameter?.ToString(), out var mode))
        {
            _periodMode = mode;
            _offset = 0;
            await LoadAsync();
        }
    }

    private async void OnPrevPeriodClicked(object? sender, EventArgs e) { if (_periodMode != 3) { _offset--; await LoadAsync(); } }
    private async void OnNextPeriodClicked(object? sender, EventArgs e) { if (_periodMode != 3 && _offset < 0) { _offset++; await LoadAsync(); } }
    private async void OnToggleVehicleClicked(object? sender, EventArgs e) { _allVehicles = !_allVehicles; await LoadAsync(); }
    private async void OnPassengerToggled(object? sender, ToggledEventArgs e) => await LoadAsync();
}
