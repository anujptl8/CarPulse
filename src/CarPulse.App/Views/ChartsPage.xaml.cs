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

    private readonly SimpleLineChartDrawable _effDraw = new() { LineColor = Color.FromArgb("#00D4B6") };
    private readonly SimpleLineChartDrawable _priceDraw = new() { LineColor = Color.FromArgb("#38BDF8"), ValueFormat = "0.#" };
    private readonly SimpleBarChartDrawable _distDraw = new() { BarColor = Color.FromArgb("#818CF8"), EmptyText = "Log refills across months to see distance" };
    private readonly MonthlySpendBarDrawable _spendDraw = new() { FuelColor = Color.FromArgb("#00D4B6") };
    private readonly HorizontalCategoryBarDrawable _catDraw = new();

    public string InitialTab { get; set; } = string.Empty;

    public ChartsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        EffView.Drawable = _effDraw;
        PriceView.Drawable = _priceDraw;
        DistView.Drawable = _distDraw;
        SpendView.Drawable = _spendDraw;
        CategoryView.Drawable = _catDraw;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (int.TryParse(InitialTab, out var t))
        {
            _tab = t == 1 ? 1 : 0;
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
        var summary = DashboardAggregator.Build(vehicle, fuel, expenses, _period, DateTime.UtcNow);

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var textCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var gridCol = isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2");

        EffTitle.Text = vehicle.IsBiFuel ? $"Efficiency Trend (Tank 1 · {eLabel})" : $"Efficiency Trend ({eLabel})";
        _effDraw.Points = summary.EfficiencySeries
            .Select(p => new ChartPoint(p.DateLocal, p.Label, UnitConverter.ConvertEfficiencyFromKmPerLiter(p.Value, s.EfficiencyUnit) ?? 0))
            .ToList();
        _effDraw.AverageLineValue = UnitConverter.ConvertEfficiencyFromKmPerLiter(summary.WeightedAvgKmPerLiter, s.EfficiencyUnit);
        _effDraw.TextColor = textCol;
        _effDraw.GridColor = gridCol;
        EffView.Invalidate();

        PriceTitle.Text = vehicle.IsBiFuel ? $"Fuel Price Trend (Tank 1 · {cur}/{vLabel})" : $"Fuel Price Trend ({cur}/{vLabel})";
        _priceDraw.Points = summary.PriceSeries
            .Select(p => new ChartPoint(p.DateLocal, p.Label, UnitConverter.ConvertPricePerLiterToDisplay(p.Value, s.VolumeUnit)))
            .ToList();
        _priceDraw.TextColor = textCol;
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
        _distDraw.GridColor = gridCol;
        DistView.Invalidate();

        _spendDraw.Bars = summary.MonthlySpendSeries;
        _spendDraw.TextColor = textCol;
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
                ExpenseGroup.Other => Color.FromArgb("#F59E0B"),
                _ => Color.FromArgb("#818CF8")
            };
            catItems.Add(new CategoryBarItem(g.Name, g.Total, $"{cur}{g.Total:N0}", col));
        }

        _catDraw.Items = catItems.OrderByDescending(c => c.Value).ToList();
        _catDraw.TextColor = isDark ? Color.FromArgb("#E2E8F0") : Color.FromArgb("#0F172A");
        _catDraw.TrackColor = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#DCE5F2");
        CategoryView.HeightRequest = Math.Max(110, _catDraw.Items.Count * 36 + 16);
        CategoryView.Invalidate();
    }

    private void UpdateTabButtons()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00C2A8") : Color.FromArgb("#0D9488");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#E2E8F0");
        var idleFg = isDark ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#0F172A");

        BtnFuelTab.BackgroundColor = _tab == 0 ? activeBg : idleBg;
        BtnFuelTab.TextColor = _tab == 0 ? activeFg : idleFg;
        BtnCostTab.BackgroundColor = _tab == 1 ? activeBg : idleBg;
        BtnCostTab.TextColor = _tab == 1 ? activeFg : idleFg;

        FuelChartsStack.IsVisible = _tab == 0;
        CostChartsStack.IsVisible = _tab == 1;
    }

    private async void OnTabClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var t))
        {
            _tab = t;
            UpdateTabButtons();
            await MotionHelper.CrossfadeAsync(_tab == 0 ? FuelChartsStack : CostChartsStack, _tab == 0 ? CostChartsStack : FuelChartsStack);
        }
    }

    private async void OnPeriodChanged(object? sender, DashboardPeriod period)
    {
        _period = period;
        await LoadAsync();
    }
}
