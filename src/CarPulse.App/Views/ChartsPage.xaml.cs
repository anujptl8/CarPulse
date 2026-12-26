using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(InitialTab), "tab")]
public partial class ChartsPage : ContentPage
{
    private readonly AppStateService _state;
    private int _tab;
    private DashboardPeriod _period = DashboardPeriod.AllTime;

    private readonly SimpleLineChartDrawable _effDraw = new() { LineColor = Color.FromArgb("#00D4B6"), EmptyText = "Log 2+ refills to plot efficiency" };
    private readonly SimpleLineChartDrawable _priceDraw = new() { LineColor = Color.FromArgb("#38BDF8"), ValueFormat = "0.#" };
    private readonly SimpleBarChartDrawable _distDraw = new() { BarColor = Color.FromArgb("#818CF8"), EmptyText = "Log refills across months to see distance" };
    private readonly HistogramChartDrawable _histDraw = new() { BarColor = Color.FromArgb("#00D4B6") };

    private readonly DonutChartDrawable _donutDraw = new();
    private readonly MonthlySpendBarDrawable _spendDraw = new() { FuelColor = Color.FromArgb("#00D4B6") };
    private readonly HorizontalCategoryBarDrawable _catDraw = new();
    private readonly SimpleLineChartDrawable _cumDraw = new() { LineColor = Color.FromArgb("#F59E0B"), UseCompactValues = true, EmptyText = "Log refills or expenses to plot cumulative spend" };

    private readonly HorizontalCategoryBarDrawable _condDraw = new() { ShowPercentage = false, EmptyText = "Log 2 full fills with tags to compare" };
    private readonly SimpleBarChartDrawable _costKmDraw = new() { BarColor = Color.FromArgb("#FB7185"), ValueFormat = "0.0#", UseCompactValues = false, EmptyText = "Need distance data across months" };
    private readonly SimpleBarChartDrawable _dowDraw = new() { BarColor = Color.FromArgb("#38BDF8"), ValueFormat = "0", UseCompactValues = false, EmptyText = "Log refills to see weekly pattern" };
    private readonly HorizontalCategoryBarDrawable _stationDraw = new() { ShowPercentage = false, EmptyText = "Add station names when logging refuels" };

    public string InitialTab { get; set; } = string.Empty;

    public ChartsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        EffView.Drawable = _effDraw;
        PriceView.Drawable = _priceDraw;
        DistView.Drawable = _distDraw;
        HistView.Drawable = _histDraw;
        DonutView.Drawable = _donutDraw;
        SpendView.Drawable = _spendDraw;
        CategoryView.Drawable = _catDraw;
        CumulativeView.Drawable = _cumDraw;
        ConditionView.Drawable = _condDraw;
        CostKmView.Drawable = _costKmDraw;
        DowView.Drawable = _dowDraw;
        StationView.Drawable = _stationDraw;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (int.TryParse(InitialTab, out var t))
        {
            _tab = Math.Clamp(t, 0, 2);
            InitialTab = string.Empty;
        }
        PeriodBar.RefreshThemeColors();
        UpdateTabButtons();
        await LoadAsync();
        await MotionHelper.AnimateEntranceAsync(RootStack);
    }

    private async Task LoadAsync()
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var s = _state.Settings;
        var cur = s.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var eLabel = UnitConverter.EfficiencyLabel(s.EfficiencyUnit);

        var fuel = FuelEfficiencyCalculator.Recalculate(await _state.Database.GetFuelEntriesAsync(vehicle.Id));
        var expenses = await _state.Database.GetExpensesAsync(vehicle.Id);
        var trips = await _state.Database.GetTripsAsync(vehicle.Id);
        var summary = DashboardAggregator.Build(vehicle, fuel, expenses, _period, DateTime.UtcNow, trips);

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var textCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var valueTextCol = isDark ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#0B1324");
        var gridCol = isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2");
        var trackCol = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#DCE5F2");

        // FUEL TAB
        var estSuffix = summary.IsEfficiencySeriesEstimated ? " · Est." : string.Empty;
        EffTitle.Text = vehicle.IsBiFuel
            ? $"Efficiency Trend (Tank 1 · {eLabel}{estSuffix})"
            : $"Efficiency Trend ({eLabel}{estSuffix})";
        _effDraw.Points = summary.EfficiencySeries
            .Select(p => new ChartPoint(p.DateLocal, p.Label, UnitConverter.ConvertEfficiencyFromKmPerLiter(p.Value, s.EfficiencyUnit) ?? 0))
            .ToList();
        _effDraw.AverageLineValue = UnitConverter.ConvertEfficiencyFromKmPerLiter(summary.WeightedAvgKmPerLiter, s.EfficiencyUnit);
        _effDraw.TextColor = textCol;
        _effDraw.ValueTextColor = valueTextCol;
        _effDraw.GridColor = gridCol;
        EffView.Invalidate();

        PriceTitle.Text = vehicle.IsBiFuel ? $"Fuel Price Trend (Tank 1 · {cur}/{vLabel})" : $"Fuel Price Trend ({cur}/{vLabel})";
        _priceDraw.Points = summary.PriceSeries
            .Select(p => new ChartPoint(p.DateLocal, p.Label, UnitConverter.ConvertPricePerLiterToDisplay(p.Value, s.VolumeUnit)))
            .ToList();
        _priceDraw.TextColor = textCol;
        _priceDraw.ValueTextColor = valueTextCol;
        _priceDraw.GridColor = gridCol;
        PriceView.Invalidate();

        var nowLocal = DateTime.Now;
        var thisMonth = new DateTime(nowLocal.Year, nowLocal.Month, 1);
        var distBars = new List<(string, double)>();
        var distSource = vehicle.IsBiFuel
            ? fuel.Where(f => (f.TankNumber <= 0 ? 1 : f.TankNumber) == 1).ToList()
            : fuel;
        for (int i = 5; i >= 0; i--)
        {
            var ms = thisMonth.AddMonths(-i);
            var me = ms.AddMonths(1);
            var km = distSource
                .Where(f => f.OccurredAtUtc.ToLocalTime() >= ms && f.OccurredAtUtc.ToLocalTime() < me)
                .Sum(f => f.ComputedDistanceKm ?? 0);
            distBars.Add((ms.ToString("MMM"), UnitConverter.FromKm(km, s.DistanceUnit)));
        }
        DistTitle.Text = $"Monthly Distance Driven ({dLabel})";
        _distDraw.Bars = distBars;
        _distDraw.TextColor = textCol;
        _distDraw.ValueTextColor = valueTextCol;
        _distDraw.GridColor = gridCol;
        DistView.Invalidate();

        HistTitle.Text = summary.IsEfficiencySeriesEstimated
            ? "Efficiency Distribution (Est. fills)"
            : "Efficiency Distribution (fills)";
        _histDraw.Buckets = summary.EfficiencyHistogram;
        _histDraw.TextColor = textCol;
        _histDraw.ValueTextColor = valueTextCol;
        _histDraw.GridColor = gridCol;
        HistView.Invalidate();

        // COSTS TAB
        _donutDraw.Slices =
        [
            new("Fuel", summary.TotalFuelCost, $"{cur}{summary.TotalFuelCost:N0}", Color.FromArgb("#00D4B6")),
            new("Service", summary.TotalServiceCost, $"{cur}{summary.TotalServiceCost:N0}", Color.FromArgb("#38BDF8")),
            new("Parts", summary.TotalPartsCost, $"{cur}{summary.TotalPartsCost:N0}", Color.FromArgb("#818CF8")),
            new("Mods", summary.TotalUpgradeCost, $"{cur}{summary.TotalUpgradeCost:N0}", Color.FromArgb("#A855F7")),
            new("Other", summary.TotalOtherCost, $"{cur}{summary.TotalOtherCost:N0}", Color.FromArgb("#F59E0B"))
        ];
        _donutDraw.CenterTitle = "TOTAL";
        _donutDraw.CenterValue = summary.TotalSpend >= 1000 ? $"{cur}{summary.TotalSpend / 1000:0.#}k" : $"{cur}{summary.TotalSpend:N0}";
        _donutDraw.TextColor = valueTextCol;
        _donutDraw.MutedColor = textCol;
        _donutDraw.EmptyRingColor = trackCol;
        DonutView.Invalidate();

        _spendDraw.Bars = summary.MonthlySpendSeries;
        _spendDraw.TextColor = textCol;
        _spendDraw.ValueTextColor = valueTextCol;
        _spendDraw.GridColor = gridCol;
        SpendView.Invalidate();

        var (startUtc, _, _) = DashboardAggregator.GetPeriodBoundsUtc(_period, DateTime.Now);
        var periodExpenses = startUtc.HasValue
            ? expenses.Where(e => e.OccurredAtUtc >= startUtc.Value).ToList()
            : expenses;

        var catItems = new List<CategoryBarItem>();
        if (summary.TotalFuelCost > 0)
            catItems.Add(new CategoryBarItem("Fuel", summary.TotalFuelCost, $"{cur}{summary.TotalFuelCost:N0}", Color.FromArgb("#00D4B6")));

        var grouped = periodExpenses
            .GroupBy(e => string.IsNullOrWhiteSpace(e.CategoryName) ? e.Group.ToString() : e.CategoryName)
            .Select(g => new { Name = g.Key, Total = g.Sum(x => x.TotalCost), Group = g.First().Group })
            .OrderByDescending(x => x.Total)
            .Take(6);

        foreach (var g in grouped)
        {
            var col = g.Group switch
            {
                ExpenseGroup.Part => Color.FromArgb("#38BDF8"),
                ExpenseGroup.Upgrade => Color.FromArgb("#A855F7"),
                ExpenseGroup.Other => Color.FromArgb("#F59E0B"),
                _ => Color.FromArgb("#818CF8")
            };
            catItems.Add(new CategoryBarItem(g.Name, g.Total, $"{cur}{g.Total:N0}", col));
        }

        _catDraw.Items = catItems.OrderByDescending(c => c.Value).ToList();
        _catDraw.TextColor = valueTextCol;
        _catDraw.TrackColor = trackCol;
        CategoryView.HeightRequest = Math.Max(110, _catDraw.Items.Count * 38 + 16);
        CategoryView.Invalidate();

        _cumDraw.Points = summary.CumulativeCostSeries;
        _cumDraw.ValuePrefix = cur;
        _cumDraw.TextColor = textCol;
        _cumDraw.ValueTextColor = valueTextCol;
        _cumDraw.GridColor = gridCol;
        CumulativeView.Invalidate();

        // INSIGHTS TAB
        ConditionTitle.Text = $"Mileage by Condition ({eLabel})";
        _condDraw.Items = summary.TagStats
            .Select(t => new CategoryBarItem(
                $"{t.Tag} ({t.Count})",
                UnitConverter.ConvertEfficiencyFromKmPerLiter(t.AvgKmPerLiter, s.EfficiencyUnit) ?? 0,
                UnitConverter.FormatEfficiency(t.AvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals),
                Color.FromArgb("#00D4B6")))
            .ToList();
        _condDraw.TextColor = valueTextCol;
        _condDraw.TrackColor = trackCol;
        ConditionView.HeightRequest = Math.Max(90, _condDraw.Items.Count * 38 + 16);
        ConditionView.Invalidate();

        CostKmTitle.Text = $"Monthly Cost / {dLabel} (6M)";
        _costKmDraw.Bars = summary.MonthlyCostPerKmSeries
            .Select(b => (b.Label, b.Value > 0 ? UnitConverter.ConvertCostPerKmToDisplay(b.Value, s.DistanceUnit) : 0))
            .ToList();
        _costKmDraw.ValuePrefix = cur;
        _costKmDraw.TextColor = textCol;
        _costKmDraw.ValueTextColor = valueTextCol;
        _costKmDraw.GridColor = gridCol;
        CostKmView.Invalidate();

        _dowDraw.Bars = summary.DayOfWeekRefuelCounts;
        _dowDraw.TextColor = textCol;
        _dowDraw.ValueTextColor = valueTextCol;
        _dowDraw.GridColor = gridCol;
        DowView.Invalidate();

        StationTitle.Text = $"Station Avg Price ({cur}/{vLabel})";
        _stationDraw.Items = summary.StationPriceStats
            .Select(st =>
            {
                var pDisp = UnitConverter.ConvertPricePerLiterToDisplay(st.AvgPricePerLiter, s.VolumeUnit);
                return new CategoryBarItem(
                    $"{st.StationName} ({st.Visits}×)",
                    pDisp,
                    $"{cur}{pDisp:0.##}/{vLabel}",
                    Color.FromArgb("#38BDF8"));
            })
            .ToList();
        _stationDraw.TextColor = valueTextCol;
        _stationDraw.TrackColor = trackCol;
        StationView.HeightRequest = Math.Max(90, _stationDraw.Items.Count * 38 + 16);
        StationView.Invalidate();
    }

    private void UpdateTabButtons()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, idx) in new[] { (BtnFuelTab, 0), (BtnCostTab, 1), (BtnInsightsTab, 2) })
        {
            var sel = _tab == idx;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }

        FuelChartsStack.IsVisible = _tab == 0;
        CostChartsStack.IsVisible = _tab == 1;
        InsightsChartsStack.IsVisible = _tab == 2;
    }

    private async void OnTabClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var t))
        {
            _tab = t;
            UpdateTabButtons();
            var show = _tab == 0 ? FuelChartsStack : _tab == 1 ? CostChartsStack : InsightsChartsStack;
            await MotionHelper.CrossfadeAsync(show);
        }
    }

    private async void OnPeriodChanged(object? sender, DashboardPeriod period)
    {
        _period = period;
        await LoadAsync();
    }
}
