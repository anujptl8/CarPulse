using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class TripLogPage : ContentPage
{
    private const string KeyTimerStartPrefix = "cp_trip_timer_start_ticks_";
    private const string KeyTimerStartOdoPrefix = "cp_trip_timer_start_odo_";

    private readonly AppStateService _state;
    private Vehicle? _vehicle;
    private double? _fuelCostPerKm;
    private bool _timerRunning;
    private bool _isSaving;

    private string TimerStartKey => $"{KeyTimerStartPrefix}{_vehicle?.Id}";
    private string TimerOdoKey => $"{KeyTimerStartOdoPrefix}{_vehicle?.Id}";

    public TripLogPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        CategoryPicker.SelectedIndex = 0;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _vehicle = await _state.EnsureActiveVehicleAsync();
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        DistanceEntry.Placeholder = $"Dist ({dLabel})";

        var fuel = await _state.Database.GetFuelEntriesAsync(_vehicle.Id);
        var summary = DashboardAggregator.Build(_vehicle, fuel, [], DashboardPeriod.AllTime, DateTime.UtcNow);
        _fuelCostPerKm = summary.FuelCostPerKm;

        var startTicks = Preferences.Default.Get(TimerStartKey, 0L);
        _timerRunning = startTicks > 0;
        if (_timerRunning)
        {
            var elapsed = DateTime.UtcNow - new DateTime(startTicks, DateTimeKind.Utc);
            TimerLabel.Text = $"Running · {(int)elapsed.TotalMinutes}m";
            TimerBtn.Text = "⏹ Stop & Fill Trip";
            var savedStartOdo = Preferences.Default.Get(TimerOdoKey, 0.0);
            if (savedStartOdo > 0 && string.IsNullOrWhiteSpace(StartOdoEntry.Text))
                StartOdoEntry.Text = UnitConverter.FromKm(savedStartOdo, s.DistanceUnit).ToString("0.#", CultureInfo.InvariantCulture);
        }
        else
        {
            TimerLabel.Text = "Idle";
            TimerBtn.Text = "▶ Start Trip";
        }

        var trips = await _state.Database.GetTripsAsync(_vehicle.Id);
        CountLabel.Text = trips.Count.ToString();
        DistLabel.Text = $"{UnitConverter.FromKm(trips.Sum(t => t.DistanceKm), s.DistanceUnit):N0} {dLabel}";
        CostLabel.Text = $"{s.CurrencySymbol}{trips.Sum(t => t.EstimatedFuelCost ?? 0):N0}";

        TripsStack.Children.Clear();
        if (trips.Count == 0)
        {
            TripsStack.Children.Add(new Label
            {
                Text = "No trips recorded yet. Use Start Trip or enter a manual trip above.",
                Style = (Style)Application.Current!.Resources["MutedLabel"],
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(12, 20)
            });
            return;
        }

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        foreach (var t in trips)
        {
            var card = new Border
            {
                BackgroundColor = isDark ? Color.FromArgb("#131D31") : Colors.White,
                Stroke = isDark ? Color.FromArgb("#24344F") : Color.FromArgb("#E2E8F0"),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(12)
            };

            var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
            var left = new VerticalStackLayout { Spacing = 2 };
            left.Add(new Label { Text = string.IsNullOrWhiteSpace(t.Title) ? t.Category : t.Title, FontFamily = "OpenSansSemibold", FontSize = 14 });
            var routeTxt = !string.IsNullOrWhiteSpace(t.StartPlace) || !string.IsNullOrWhiteSpace(t.EndPlace)
                ? $"{t.StartPlace} → {t.EndPlace}".Trim(' ', '→')
                : t.Category;
            left.Add(new Label { Text = $"{t.StartedAtUtc.ToLocalTime().ToString(s.DateFormat)} · {routeTxt}", FontSize = 12, TextColor = Color.FromArgb("#94A3B8") });
            if (!string.IsNullOrWhiteSpace(t.Notes))
                left.Add(new Label { Text = t.Notes, FontSize = 11, TextColor = Color.FromArgb("#64748B") });
            row.Add(left, 0, 0);

            var right = new VerticalStackLayout { Spacing = 3, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
            right.Add(new Label { Text = $"{UnitConverter.FromKm(t.DistanceKm, s.DistanceUnit):0.#} {dLabel}", FontFamily = "OpenSansSemibold", FontSize = 14, HorizontalTextAlignment = TextAlignment.End, TextColor = Color.FromArgb("#14B8A6") });
            if (t.EstimatedFuelCost.HasValue)
                right.Add(new Label { Text = $"~ {s.CurrencySymbol}{t.EstimatedFuelCost.Value:N0}", FontSize = 11, TextColor = Color.FromArgb("#94A3B8"), HorizontalTextAlignment = TextAlignment.End });

            var delBtn = new Button { Text = "Delete", FontSize = 10, Padding = new Thickness(8, 2), MinimumHeightRequest = 26, BackgroundColor = Color.FromArgb("#334155"), TextColor = Colors.White };
            delBtn.Clicked += async (_, _) =>
            {
                var ok = await DisplayAlertAsync("Delete Trip", "Delete this recorded trip?", "Delete", "Cancel");
                if (!ok) return;
                await _state.Database.DeleteTripAsync(t.Id);
                _state.NotifyDataChanged();
                await LoadAsync();
            };
            right.Add(delBtn);
            row.Add(right, 1, 0);

            card.Content = row;
            TripsStack.Children.Add(card);
        }
    }

    private async void OnTimerClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null) return;
        if (!_timerRunning)
        {
            var latestOdo = await _state.Database.GetLatestOdometerKmAsync(_vehicle);
            Preferences.Default.Set(TimerStartKey, DateTime.UtcNow.Ticks);
            Preferences.Default.Set(TimerOdoKey, latestOdo);
            await LoadAsync();
        }
        else
        {
            var startTicks = Preferences.Default.Get(TimerStartKey, 0L);
            Preferences.Default.Remove(TimerStartKey);
            Preferences.Default.Remove(TimerOdoKey);
            if (startTicks > 0)
            {
                var mins = Math.Max(1, (int)(DateTime.UtcNow - new DateTime(startTicks, DateTimeKind.Utc)).TotalMinutes);
                if (string.IsNullOrWhiteSpace(NotesEntry.Text))
                    NotesEntry.Text = $"Duration: {mins} min";
                _pendingStartedUtc = new DateTime(startTicks, DateTimeKind.Utc);
                _pendingEndedUtc = DateTime.UtcNow;
            }
            _timerRunning = false;
            TimerLabel.Text = "Stopped — enter distance & save";
            TimerBtn.Text = "▶ Start Trip";
            EndOdoEntry.Focus();
        }
    }

    private DateTime? _pendingStartedUtc;
    private DateTime? _pendingEndedUtc;

    private void OnOdoChanged(object? sender, TextChangedEventArgs e)
    {
        var start = ParseOpt(StartOdoEntry.Text);
        var end = ParseOpt(EndOdoEntry.Text);
        if (start.HasValue && end.HasValue && end.Value >= start.Value)
            DistanceEntry.Text = (end.Value - start.Value).ToString("0.#", CultureInfo.InvariantCulture);
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_vehicle == null || _isSaving) return;
        _isSaving = true;
        try
        {
            var s = _state.Settings;
            var distDisp = ParseOpt(DistanceEntry.Text);
            var startOdoRaw = ParseOpt(StartOdoEntry.Text);
            var endOdoRaw = ParseOpt(EndOdoEntry.Text);

            if (startOdoRaw is < 0 || endOdoRaw is < 0)
            {
                await DisplayAlertAsync("Invalid Odometer", "Odometer readings cannot be negative.", "OK");
                return;
            }
            if (startOdoRaw.HasValue && endOdoRaw.HasValue && endOdoRaw.Value < startOdoRaw.Value)
            {
                await DisplayAlertAsync("Invalid Odometer", "End odometer cannot be lower than start odometer.", "OK");
                return;
            }

            if (!distDisp.HasValue && startOdoRaw.HasValue && endOdoRaw.HasValue)
                distDisp = endOdoRaw.Value - startOdoRaw.Value;

            if (distDisp is not > 0)
            {
                await DisplayAlertAsync("Missing Distance", "Enter trip distance or both start and end odometer readings.", "OK");
                return;
            }

            var distKm = UnitConverter.ToKm(distDisp.Value, s.DistanceUnit);
            var trip = new TripEntry
            {
                VehicleId = _vehicle.Id,
                Title = TitleEntry.Text?.Trim() ?? string.Empty,
                Category = CategoryPicker.SelectedItem?.ToString() ?? "Personal",
                StartPlace = StartPlaceEntry.Text?.Trim() ?? string.Empty,
                EndPlace = EndPlaceEntry.Text?.Trim() ?? string.Empty,
                StartedAtUtc = _pendingStartedUtc ?? DateTime.UtcNow,
                EndedAtUtc = _pendingEndedUtc,
                StartOdometerKm = startOdoRaw.HasValue ? UnitConverter.ToKm(startOdoRaw.Value, s.DistanceUnit) : null,
                EndOdometerKm = endOdoRaw.HasValue ? UnitConverter.ToKm(endOdoRaw.Value, s.DistanceUnit) : null,
                DistanceKm = distKm,
                EstimatedFuelCost = _fuelCostPerKm.HasValue ? Math.Round(distKm * _fuelCostPerKm.Value, 2) : null,
                Notes = NotesEntry.Text?.Trim() ?? string.Empty
            };

            await _state.Database.SaveTripAsync(trip);
            _pendingStartedUtc = null;
            _pendingEndedUtc = null;
            TitleEntry.Text = StartPlaceEntry.Text = EndPlaceEntry.Text = StartOdoEntry.Text = EndOdoEntry.Text = DistanceEntry.Text = NotesEntry.Text = string.Empty;
            _state.NotifyDataChanged();
            await LoadAsync();
        }
        finally
        {
            _isSaving = false;
        }
    }

    private static double? ParseOpt(string? text) => NumberParser.ParseFlexibleDouble(text);
}
