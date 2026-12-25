using System.Globalization;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class CalculatorPage : ContentPage
{
    private readonly AppStateService _state;
    private int _mode; // 0 = Trip Cost, 1 = Max Range, 2 = Quick Efficiency
    private double? _lastPriceDisp;
    private double? _avgKmPerL;
    private bool _initialized;

    public CalculatorPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var fuel = await _state.Database.GetFuelEntriesAsync(vehicle.Id);
        var summary = DashboardAggregator.Build(vehicle, fuel, [], DashboardPeriod.AllTime, DateTime.UtcNow);
        var s = _state.Settings;

        _lastPriceDisp = summary.LastFillUp?.PricePerLiter is > 0
            ? UnitConverter.ConvertPricePerLiterToDisplay(summary.LastFillUp.PricePerLiter, s.VolumeUnit)
            : null;
        _avgKmPerL = summary.WeightedAvgKmPerLiter;
        if (!_initialized)
        {
            _initialized = true;
            ApplyModeUi();
        }
        Calculate();
    }

    private void ApplyModeUi()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, m) in new[] { (BtnTripCost, 0), (BtnRange, 1), (BtnQuickEff, 2) })
        {
            var sel = _mode == m;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }

        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var eLabel = UnitConverter.EfficiencyLabel(s.EfficiencyUnit);
        var cur = s.CurrencySymbol;
        var effDisp = UnitConverter.ConvertEfficiencyFromKmPerLiter(_avgKmPerL, s.EfficiencyUnit);

        if (_mode == 0)
        {
            Field1Label.Text = $"Distance ({dLabel})";
            Field2Label.Text = $"Price / {vLabel} ({cur})";
            Field3Label.Text = $"Consumption ({eLabel})";
            Field1Entry.Text = "100";
            Field2Entry.Text = _lastPriceDisp.HasValue ? _lastPriceDisp.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            Field3Entry.Text = effDisp.HasValue ? effDisp.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            ResultTitleLabel.Text = "ESTIMATED TRIP COST";
            PrefillHint.Text = _avgKmPerL.HasValue
                ? "Pre-filled from your latest fuel price and average consumption."
                : "Pre-filled where data exists. Log more fills for automatic averages.";
        }
        else if (_mode == 1)
        {
            Field1Label.Text = $"Fuel Budget ({cur})";
            Field2Label.Text = $"Price / {vLabel} ({cur})";
            Field3Label.Text = $"Consumption ({eLabel})";
            Field1Entry.Text = "1000";
            Field2Entry.Text = _lastPriceDisp.HasValue ? _lastPriceDisp.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            Field3Entry.Text = effDisp.HasValue ? effDisp.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            ResultTitleLabel.Text = "ESTIMATED DRIVING RANGE";
            PrefillHint.Text = "Shows how far your budget will take you at your average efficiency.";
        }
        else
        {
            Field1Label.Text = $"Distance Driven ({dLabel})";
            Field2Label.Text = $"Fuel Used ({vLabel})";
            Field3Label.Text = $"Price / {vLabel} ({cur}, optional)";
            Field1Entry.Text = "400";
            Field2Entry.Text = "25";
            Field3Entry.Text = _lastPriceDisp.HasValue ? _lastPriceDisp.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            ResultTitleLabel.Text = "CALCULATED EFFICIENCY";
            PrefillHint.Text = "Quick check without adding a fuel entry.";
        }
    }

    private void Calculate()
    {
        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var cur = s.CurrencySymbol;
        var f1 = ParseOpt(Field1Entry.Text);
        var f2 = ParseOpt(Field2Entry.Text);
        var f3 = ParseOpt(Field3Entry.Text);

        if (_mode == 0)
        {
            if (f1 is not > 0 || f2 is not > 0 || f3 is not > 0)
            {
                ResultMainLabel.Text = "—";
                ResultSubLabel.Text = "Enter distance, price, and consumption";
                return;
            }
            var distKm = UnitConverter.ToKm(f1.Value, s.DistanceUnit);
            var pricePerL = UnitConverter.ConvertPricePerDisplayToLiter(f2.Value, s.VolumeUnit);
            var kmPerL = ToKmPerLiter(f3.Value, s.EfficiencyUnit);
            if (kmPerL <= 0) return;

            var liters = distKm / kmPerL;
            var cost = liters * pricePerL;
            var volDisp = UnitConverter.FromLiters(liters, s.VolumeUnit);
            var costPerDist = f1.Value > 0 ? cost / f1.Value : 0;

            ResultMainLabel.Text = $"{cur}{cost:N2}";
            ResultSubLabel.Text = $"Fuel needed: {volDisp:0.00} {vLabel} · {cur}{costPerDist:0.00}/{dLabel}";
        }
        else if (_mode == 1)
        {
            if (f1 is not > 0 || f2 is not > 0 || f3 is not > 0)
            {
                ResultMainLabel.Text = "—";
                ResultSubLabel.Text = "Enter budget, price, and consumption";
                return;
            }
            var pricePerL = UnitConverter.ConvertPricePerDisplayToLiter(f2.Value, s.VolumeUnit);
            var kmPerL = ToKmPerLiter(f3.Value, s.EfficiencyUnit);
            var liters = f1.Value / pricePerL;
            var distKm = liters * kmPerL;
            var distDisp = UnitConverter.FromKm(distKm, s.DistanceUnit);
            var volDisp = UnitConverter.FromLiters(liters, s.VolumeUnit);

            ResultMainLabel.Text = $"{distDisp:N0} {dLabel}";
            ResultSubLabel.Text = $"Buys {volDisp:0.00} {vLabel} at {cur}{f2.Value:0.##}/{vLabel}";
        }
        else
        {
            if (f1 is not > 0 || f2 is not > 0)
            {
                ResultMainLabel.Text = "—";
                ResultSubLabel.Text = "Enter distance and fuel used";
                return;
            }
            var distKm = UnitConverter.ToKm(f1.Value, s.DistanceUnit);
            var liters = UnitConverter.ToLiters(f2.Value, s.VolumeUnit);
            var kmPerL = distKm / liters;
            ResultMainLabel.Text = UnitConverter.FormatEfficiency(kmPerL, s.EfficiencyUnit);
            var alt = s.EfficiencyUnit == EfficiencyUnit.LitersPer100Km
                ? UnitConverter.FormatEfficiency(kmPerL, EfficiencyUnit.KmPerLiter)
                : UnitConverter.FormatEfficiency(kmPerL, EfficiencyUnit.LitersPer100Km);
            var sub = $"Also {alt}";
            if (f3 is > 0)
            {
                var cost = f2.Value * f3.Value;
                sub += $" · {cur}{cost / f1.Value:0.00}/{dLabel}";
            }
            ResultSubLabel.Text = sub;
        }
    }

    private static double ToKmPerLiter(double displayValue, EfficiencyUnit unit) => unit switch
    {
        EfficiencyUnit.LitersPer100Km => displayValue > 0 ? 100.0 / displayValue : 0,
        EfficiencyUnit.MpgUs => displayValue / (UnitConverter.LitersPerUsGallon / UnitConverter.KmPerMile),
        EfficiencyUnit.MpgUk => displayValue / (UnitConverter.LitersPerUkGallon / UnitConverter.KmPerMile),
        _ => displayValue
    };

    private void OnModeClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var m))
        {
            _mode = m;
            ApplyModeUi();
            Calculate();
        }
    }

    private void OnInputChanged(object? sender, TextChangedEventArgs e) => Calculate();

    private static double? ParseOpt(string? text) => NumberParser.ParseFlexibleDouble(text);
}
