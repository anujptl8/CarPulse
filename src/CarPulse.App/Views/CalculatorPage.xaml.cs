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
    private bool _syncing;

    private double _step1 = 10, _step2 = 1, _step3 = 0.5;
    private string _unit1 = "", _unit2 = "", _unit3 = "";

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

        foreach (var (btn, m) in new[] { (BtnTripCost, 0), (BtnRange, 1), (BtnQuickEff, 2) })
        {
            var sel = _mode == m;
            btn.BackgroundColor = sel ? activeBg : Colors.Transparent;
            btn.TextColor = sel ? activeFg : (isDark ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#334155"));
            btn.BorderWidth = 0;
        }

        var s = _state.Settings;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var eLabel = UnitConverter.EfficiencyLabel(s.EfficiencyUnit);
        var cur = s.CurrencySymbol;
        var effDisp = UnitConverter.ConvertEfficiencyFromKmPerLiter(_avgKmPerL, s.EfficiencyUnit);

        _syncing = true;
        try
        {
            if (_mode == 0)
            {
                var defDist = 100.0;
                var defPrice = _lastPriceDisp ?? 100.0;
                var defEff = effDisp ?? 15.0;
                _step1 = 10; _step2 = 1; _step3 = 0.5;
                _unit1 = dLabel; _unit2 = $"{cur}/{vLabel}"; _unit3 = eLabel;

                Field1Label.Text = $"Distance ({dLabel})";
                Field2Label.Text = $"Price / {vLabel} ({cur})";
                Field3Label.Text = $"Consumption ({eLabel})";
                ConfigureSlider(Field1Slider, 5, 1000, defDist);
                ConfigureSlider(Field2Slider, 20, Math.Max(200, Math.Ceiling(defPrice * 1.5)), defPrice);
                ConfigureSlider(Field3Slider, 2, Math.Max(40, Math.Ceiling(defEff * 1.5)), defEff);

                Field1Entry.Text = defDist.ToString("0.#", CultureInfo.InvariantCulture);
                Field2Entry.Text = defPrice.ToString("0.##", CultureInfo.InvariantCulture);
                Field3Entry.Text = defEff.ToString("0.##", CultureInfo.InvariantCulture);

                ResultTitleLabel.Text = "ESTIMATED TRIP COST";
                SubMetric1Label.Text = "FUEL NEEDED";
                SubMetric2Label.Text = $"COST / {dLabel.ToUpperInvariant()}";
                PrefillHint.Text = _avgKmPerL.HasValue
                    ? "Drag sliders, tap −/+, or type. Pre-filled from your latest fuel price and average mileage."
                    : "Drag sliders, tap −/+, or type. Log more fills for automatic averages.";
            }
            else if (_mode == 1)
            {
                var defBudget = 1000.0;
                var defPrice = _lastPriceDisp ?? 100.0;
                var defEff = effDisp ?? 15.0;
                _step1 = 100; _step2 = 1; _step3 = 0.5;
                _unit1 = cur; _unit2 = $"{cur}/{vLabel}"; _unit3 = eLabel;

                Field1Label.Text = $"Fuel Budget ({cur})";
                Field2Label.Text = $"Price / {vLabel} ({cur})";
                Field3Label.Text = $"Consumption ({eLabel})";
                ConfigureSlider(Field1Slider, 100, 10000, defBudget);
                ConfigureSlider(Field2Slider, 20, Math.Max(200, Math.Ceiling(defPrice * 1.5)), defPrice);
                ConfigureSlider(Field3Slider, 2, Math.Max(40, Math.Ceiling(defEff * 1.5)), defEff);

                Field1Entry.Text = defBudget.ToString("0", CultureInfo.InvariantCulture);
                Field2Entry.Text = defPrice.ToString("0.##", CultureInfo.InvariantCulture);
                Field3Entry.Text = defEff.ToString("0.##", CultureInfo.InvariantCulture);

                ResultTitleLabel.Text = "ESTIMATED DRIVING RANGE";
                SubMetric1Label.Text = "FUEL BOUGHT";
                SubMetric2Label.Text = $"PRICE / {vLabel.ToUpperInvariant()}";
                PrefillHint.Text = "Shows how far your budget takes you at your average efficiency.";
            }
            else
            {
                var defDist = 400.0;
                var defFuel = 25.0;
                var defPrice = _lastPriceDisp ?? 100.0;
                _step1 = 10; _step2 = 1; _step3 = 1;
                _unit1 = dLabel; _unit2 = vLabel; _unit3 = $"{cur}/{vLabel}";

                Field1Label.Text = $"Distance Driven ({dLabel})";
                Field2Label.Text = $"Fuel Used ({vLabel})";
                Field3Label.Text = $"Price / {vLabel} ({cur}, optional)";
                ConfigureSlider(Field1Slider, 10, 1200, defDist);
                ConfigureSlider(Field2Slider, 1, 100, defFuel);
                ConfigureSlider(Field3Slider, 20, Math.Max(200, Math.Ceiling(defPrice * 1.5)), defPrice);

                Field1Entry.Text = defDist.ToString("0.#", CultureInfo.InvariantCulture);
                Field2Entry.Text = defFuel.ToString("0.#", CultureInfo.InvariantCulture);
                Field3Entry.Text = defPrice.ToString("0.##", CultureInfo.InvariantCulture);

                ResultTitleLabel.Text = "CALCULATED EFFICIENCY";
                SubMetric1Label.Text = "ALT UNIT";
                SubMetric2Label.Text = $"COST / {dLabel.ToUpperInvariant()}";
                PrefillHint.Text = "Quick check without adding a fuel log.";
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private static void ConfigureSlider(Slider slider, double min, double max, double val)
    {
        slider.Minimum = min;
        slider.Maximum = max;
        slider.Value = Math.Clamp(val, min, max);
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

        Field1ValueBadge.Text = f1.HasValue ? $"{f1.Value:0.##} {_unit1}" : "—";
        Field2ValueBadge.Text = f2.HasValue ? $"{f2.Value:0.##} {_unit2}" : "—";
        Field3ValueBadge.Text = f3.HasValue ? $"{f3.Value:0.##} {_unit3}" : "—";

        if (_mode == 0)
        {
            if (f1 is not > 0 || f2 is not > 0 || f3 is not > 0)
            {
                ResultMainLabel.Text = "—";
                SubMetric1Value.Text = "—";
                SubMetric2Value.Text = "—";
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
            SubMetric1Value.Text = $"{volDisp:0.00} {vLabel}";
            SubMetric2Value.Text = $"{cur}{costPerDist:0.00}/{dLabel}";
        }
        else if (_mode == 1)
        {
            if (f1 is not > 0 || f2 is not > 0 || f3 is not > 0)
            {
                ResultMainLabel.Text = "—";
                SubMetric1Value.Text = "—";
                SubMetric2Value.Text = "—";
                return;
            }
            var pricePerL = UnitConverter.ConvertPricePerDisplayToLiter(f2.Value, s.VolumeUnit);
            var kmPerL = ToKmPerLiter(f3.Value, s.EfficiencyUnit);
            var liters = f1.Value / pricePerL;
            var distKm = liters * kmPerL;
            var distDisp = UnitConverter.FromKm(distKm, s.DistanceUnit);
            var volDisp = UnitConverter.FromLiters(liters, s.VolumeUnit);

            ResultMainLabel.Text = $"{distDisp:N0} {dLabel}";
            SubMetric1Value.Text = $"{volDisp:0.00} {vLabel}";
            SubMetric2Value.Text = $"{cur}{f2.Value:0.##}/{vLabel}";
        }
        else
        {
            if (f1 is not > 0 || f2 is not > 0)
            {
                ResultMainLabel.Text = "—";
                SubMetric1Value.Text = "—";
                SubMetric2Value.Text = "—";
                return;
            }
            var distKm = UnitConverter.ToKm(f1.Value, s.DistanceUnit);
            var liters = UnitConverter.ToLiters(f2.Value, s.VolumeUnit);
            var kmPerL = distKm / liters;
            ResultMainLabel.Text = UnitConverter.FormatEfficiency(kmPerL, s.EfficiencyUnit);
            SubMetric1Value.Text = s.EfficiencyUnit == EfficiencyUnit.LitersPer100Km
                ? UnitConverter.FormatEfficiency(kmPerL, EfficiencyUnit.KmPerLiter)
                : UnitConverter.FormatEfficiency(kmPerL, EfficiencyUnit.LitersPer100Km);
            SubMetric2Value.Text = f3 is > 0 ? $"{cur}{(f2.Value * f3.Value) / f1.Value:0.00}/{dLabel}" : "—";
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

    private void OnResetDefaultsClicked(object? sender, EventArgs e)
    {
        ApplyModeUi();
        Calculate();
    }

    private void OnStepClicked(object? sender, EventArgs e)
    {
        if (sender is not Button b || b.CommandParameter is not string p) return;
        var parts = p.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var field) || !int.TryParse(parts[1], out var dir)) return;

        var (entry, slider, step) = field switch
        {
            1 => (Field1Entry, Field1Slider, _step1),
            2 => (Field2Entry, Field2Slider, _step2),
            _ => (Field3Entry, Field3Slider, _step3)
        };
        var cur = ParseOpt(entry.Text) ?? slider.Value;
        var next = Math.Max(0.1, Math.Round((cur + dir * step) * 100.0) / 100.0);
        if (next > slider.Maximum) slider.Maximum = Math.Ceiling(next * 1.2);
        if (next < slider.Minimum) slider.Minimum = Math.Max(0, Math.Floor(next));

        _syncing = true;
        try
        {
            entry.Text = next.ToString("0.##", CultureInfo.InvariantCulture);
            slider.Value = Math.Clamp(next, slider.Minimum, slider.Maximum);
        }
        finally { _syncing = false; }
        Calculate();
    }

    private void OnSliderChanged(object? sender, ValueChangedEventArgs e)
    {
        if (_syncing || sender is not Slider slider) return;
        var (entry, step) = ReferenceEquals(slider, Field1Slider)
            ? (Field1Entry, _step1)
            : ReferenceEquals(slider, Field2Slider)
                ? (Field2Entry, _step2)
                : (Field3Entry, _step3);

        var snapped = step >= 1 ? Math.Round(e.NewValue / Math.Max(1, step >= 10 ? 5 : 1)) * Math.Max(1, step >= 10 ? 5 : 1) : Math.Round(e.NewValue * 2.0) / 2.0;
        _syncing = true;
        try { entry.Text = snapped.ToString("0.##", CultureInfo.InvariantCulture); }
        finally { _syncing = false; }
        Calculate();
    }

    private void OnInputChanged(object? sender, TextChangedEventArgs e)
    {
        if (_syncing || sender is not Entry entry) return;
        var val = ParseOpt(entry.Text);
        if (val is > 0)
        {
            var slider = ReferenceEquals(entry, Field1Entry) ? Field1Slider
                : ReferenceEquals(entry, Field2Entry) ? Field2Slider
                : Field3Slider;
            _syncing = true;
            try
            {
                if (val.Value > slider.Maximum) slider.Maximum = Math.Ceiling(val.Value * 1.2);
                slider.Value = Math.Clamp(val.Value, slider.Minimum, slider.Maximum);
            }
            finally { _syncing = false; }
        }
        Calculate();
    }

    private static double? ParseOpt(string? text) => NumberParser.ParseFlexibleDouble(text);
}
