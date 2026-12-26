using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(InitialTab), "tab")]
public partial class StatsPage : ContentPage
{
    private readonly AppStateService _state;
    private int _tab;
    private readonly DonutChartDrawable _donutDraw = new();
    private readonly SimpleBarChartDrawable _distBarDraw = new() { BarColor = Color.FromArgb("#818CF8"), EmptyText = "Log refills across months to see distance" };
    private readonly HorizontalCategoryBarDrawable _tagBarDraw = new() { ShowPercentage = false, EmptyText = "Log 2 full fills with tags" };

    public string InitialTab { get; set; } = string.Empty;

    public StatsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        CostDonutView.Drawable = _donutDraw;
        DistBarView.Drawable = _distBarDraw;
        TagBarsView.Drawable = _tagBarDraw;
        UpdateTabUi();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (int.TryParse(InitialTab, out var t))
        {
            _tab = Math.Clamp(t, 0, 2);
            InitialTab = string.Empty;
        }
        UpdateTabUi();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var fuel = FuelEfficiencyCalculator.Recalculate(await _state.Database.GetFuelEntriesAsync(vehicle.Id));
        var exp = await _state.Database.GetExpensesAsync(vehicle.Id);
        var trips = await _state.Database.GetTripsAsync(vehicle.Id);
        var reminders = await _state.Database.GetRemindersAsync(vehicle.Id);
        var s = _state.Settings;
        var cur = s.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var decFmt = s.ShowThreeDecimals ? "0.###" : "0.##";

        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var textCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        var valueTextCol = isDark ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#0B1324");
        var gridCol = isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2");
        var trackCol = isDark ? Color.FromArgb("#172338") : Color.FromArgb("#DCE5F2");

        var sum = DashboardAggregator.Build(vehicle, fuel, exp, DashboardPeriod.AllTime, DateTime.UtcNow, trips);

        // Fill-ups
        FillsTotalLabel.Text = sum.FillUpCount.ToString();
        FillsThisYear.Text = $"{sum.FillUpCountCompare.ThisYear:0}";
        FillsPrevYear.Text = $"{sum.FillUpCountCompare.PreviousYear:0}";
        FillsThisMonth.Text = $"{sum.FillUpCountCompare.ThisMonth:0}";
        FillsPrevMonth.Text = $"{sum.FillUpCountCompare.PreviousMonth:0}";

        string Vol(double l) => $"{UnitConverter.FromLiters(l, s.VolumeUnit).ToString(decFmt)} {vLabel}";
        VolTotalLabel.Text = Vol(sum.TotalFuelVolumeLiters);
        VolThisYear.Text = Vol(sum.FuelVolumeCompare.ThisYear);
        VolPrevYear.Text = Vol(sum.FuelVolumeCompare.PreviousYear);
        VolThisMonth.Text = Vol(sum.FuelVolumeCompare.ThisMonth);
        VolPrevMonth.Text = Vol(sum.FuelVolumeCompare.PreviousMonth);
        VolMinLabel.Text = sum.MinFillVolumeLiters.HasValue ? Vol(sum.MinFillVolumeLiters.Value) : "—";
        VolMaxLabel.Text = sum.MaxFillVolumeLiters.HasValue ? Vol(sum.MaxFillVolumeLiters.Value) : "—";
        VolAvgLabel.Text = sum.AvgFillVolumeLiters.HasValue ? Vol(sum.AvgFillVolumeLiters.Value) : "—";
        AvgDaysFillLabel.Text = sum.AvgDaysBetweenFills.HasValue ? $"{sum.AvgDaysBetweenFills.Value:0.#} d" : "—";

        AvgEffCaption.Text = sum.IsEstimatedAverage
            ? "Estimated Avg Consumption (from partial fills)"
            : "Average Fuel Consumption";
        AvgEffLabel.Text = sum.IsEstimatedAverage && sum.WeightedAvgKmPerLiter.HasValue
            ? $"~ {UnitConverter.FormatEfficiency(sum.WeightedAvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals)}"
            : UnitConverter.FormatEfficiency(sum.WeightedAvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        BestEffLabel.Text = UnitConverter.FormatEfficiency(sum.BestKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        WorstEffLabel.Text = UnitConverter.FormatEfficiency(sum.WorstKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        MedianEffLabel.Text = UnitConverter.FormatEfficiency(sum.MedianKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        RecentAvgEffLabel.Text = UnitConverter.FormatEfficiency(sum.RecentAvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        StdDevEffLabel.Text = sum.EffStdDevKmPerLiter.HasValue
            ? $"±{sum.EffStdDevKmPerLiter.Value:0.0#} km/L"
            : "—";

        PriceCaptionLabel.Text = $"Fuel Price ({cur}/{vLabel})";
        string Price(double p) => $"{cur}{UnitConverter.ConvertPricePerLiterToDisplay(p, s.VolumeUnit).ToString(decFmt)}";
        PriceAvgLabel.Text = sum.AvgPricePerLiter.HasValue ? Price(sum.AvgPricePerLiter.Value) : "—";
        PriceMinLabel.Text = sum.MinPricePerLiter.HasValue ? Price(sum.MinPricePerLiter.Value) : "—";
        PriceMaxLabel.Text = sum.MaxPricePerLiter.HasValue ? Price(sum.MaxPricePerLiter.Value) : "—";

        TagStatsCard.IsVisible = sum.TagStats.Count > 0;
        if (sum.TagStats.Count > 0)
        {
            _tagBarDraw.Items = sum.TagStats
                .Select(t => new CategoryBarItem(
                    $"{t.Tag} ({t.Count})",
                    UnitConverter.ConvertEfficiencyFromKmPerLiter(t.AvgKmPerLiter, s.EfficiencyUnit) ?? 0,
                    UnitConverter.FormatEfficiency(t.AvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals),
                    Color.FromArgb("#00D4B6")))
                .ToList();
            _tagBarDraw.TextColor = valueTextCol;
            _tagBarDraw.TrackColor = trackCol;
            TagBarsView.HeightRequest = Math.Max(90, _tagBarDraw.Items.Count * 36 + 16);
            TagBarsView.Invalidate();
        }

        // Costs
        string Money(double v) => $"{cur}{v:N2}";
        string MoneyInt(double v) => $"{cur}{v:N0}";
        CostPerDistCaption.Text = $"Avg cost / {dLabel}";
        CostPerDistLabel.Text = sum.TotalCostPerKm.HasValue
            ? $"{cur}{UnitConverter.ConvertCostPerKmToDisplay(sum.TotalCostPerKm.Value, s.DistanceUnit):0.00}"
            : "—";
        FuelOnlyCostPerDistLabel.Text = sum.FuelCostPerKm.HasValue
            ? $"Fuel: {cur}{UnitConverter.ConvertCostPerKmToDisplay(sum.FuelCostPerKm.Value, s.DistanceUnit):0.00}/{dLabel}"
            : "Fuel: —";
        ServiceCostPerDistLabel.Text = sum.ServiceCostPerKm.HasValue
            ? $"Maint: {cur}{UnitConverter.ConvertCostPerKmToDisplay(sum.ServiceCostPerKm.Value, s.DistanceUnit):0.00}/{dLabel}"
            : "Maint: —";

        ProjAnnualCostLabel.Text = sum.ProjectedAnnualCost.HasValue ? MoneyInt(sum.ProjectedAnnualCost.Value) : "—";
        AvgMonthlyTotalLabel.Text = sum.AvgMonthlyTotalCost.HasValue ? $"Avg/mo: {MoneyInt(sum.AvgMonthlyTotalCost.Value)}" : "Avg/mo: —";
        ExpenseCountLabel.Text = $"{sum.FillUpCount} fills · {sum.ExpenseCount} expenses";

        _donutDraw.Slices =
        [
            new("Fuel", sum.TotalFuelCost, MoneyInt(sum.TotalFuelCost), Color.FromArgb("#00D4B6")),
            new("Service", sum.TotalServiceCost, MoneyInt(sum.TotalServiceCost), Color.FromArgb("#38BDF8")),
            new("Parts", sum.TotalPartsCost, MoneyInt(sum.TotalPartsCost), Color.FromArgb("#818CF8")),
            new("Mods", sum.TotalUpgradeCost, MoneyInt(sum.TotalUpgradeCost), Color.FromArgb("#A855F7")),
            new("Other", sum.TotalOtherCost, MoneyInt(sum.TotalOtherCost), Color.FromArgb("#F59E0B"))
        ];
        _donutDraw.CenterTitle = "TOTAL";
        _donutDraw.CenterValue = sum.TotalSpend >= 1000 ? $"{cur}{sum.TotalSpend / 1000:0.#}k" : MoneyInt(sum.TotalSpend);
        _donutDraw.TextColor = valueTextCol;
        _donutDraw.MutedColor = textCol;
        _donutDraw.EmptyRingColor = trackCol;
        CostDonutView.Invalidate();

        TotalCostAllLabel.Text = Money(sum.TotalCostCompare.AllTime);
        TotThisYear.Text = Money(sum.TotalCostCompare.ThisYear);
        TotPrevYear.Text = Money(sum.TotalCostCompare.PreviousYear);
        TotThisMonth.Text = Money(sum.TotalCostCompare.ThisMonth);
        TotPrevMonth.Text = Money(sum.TotalCostCompare.PreviousMonth);

        FuelCostAllLabel.Text = Money(sum.FuelCostCompare.AllTime);
        FuelThisYear.Text = Money(sum.FuelCostCompare.ThisYear);
        FuelPrevYear.Text = Money(sum.FuelCostCompare.PreviousYear);
        FuelThisMonth.Text = Money(sum.FuelCostCompare.ThisMonth);
        FuelPrevMonth.Text = Money(sum.FuelCostCompare.PreviousMonth);

        OtherCostAllLabel.Text = Money(sum.NonFuelCostCompare.AllTime);
        OthThisYear.Text = Money(sum.NonFuelCostCompare.ThisYear);
        OthPrevYear.Text = Money(sum.NonFuelCostCompare.PreviousYear);
        OthThisMonth.Text = Money(sum.NonFuelCostCompare.ThisMonth);
        OthPrevMonth.Text = Money(sum.NonFuelCostCompare.PreviousMonth);

        MostExpMonthLabel.Text = !string.IsNullOrWhiteSpace(sum.MostExpensiveMonthLabel)
            ? $"{sum.MostExpensiveMonthLabel} ({MoneyInt(sum.MostExpensiveMonthCost)})"
            : "—";
        AvgExpenseLabel.Text = sum.AvgExpenseCost.HasValue ? MoneyInt(sum.AvgExpenseCost.Value) : "—";
        TopExpenseLabel.Text = !string.IsNullOrWhiteSpace(sum.TopExpenseTitle)
            ? $"{sum.TopExpenseTitle} ({MoneyInt(sum.TopExpenseCost)})"
            : "—";

        // Driving tab
        TotalDistLabel.Text = $"{UnitConverter.FromKm(sum.DistanceDrivenKm, s.DistanceUnit):N0} {dLabel}";
        AvgDailyDistLabel.Text = sum.AvgDailyKm.HasValue
            ? $"{UnitConverter.FromKm(sum.AvgDailyKm.Value, s.DistanceUnit):0.#} {dLabel}"
            : "—";
        AvgMonthlyDistLabel.Text = sum.AvgDailyKm.HasValue
            ? $"{UnitConverter.FromKm(sum.AvgDailyKm.Value * 30.4375, s.DistanceUnit):N0} {dLabel}"
            : "—";
        ProjAnnualDistLabel.Text = sum.ProjectedAnnualKm.HasValue
            ? $"{UnitConverter.FromKm(sum.ProjectedAnnualKm.Value, s.DistanceUnit):N0} {dLabel}"
            : "—";
        CurrentOdoLabel.Text = sum.LatestOdometerKm.HasValue
            ? $"{UnitConverter.FromKm(sum.LatestOdometerKm.Value, s.DistanceUnit):N0} {dLabel}"
            : "—";

        MaxDistGapLabel.Text = sum.MaxDistanceBetweenFillsKm.HasValue
            ? $"{UnitConverter.FromKm(sum.MaxDistanceBetweenFillsKm.Value, s.DistanceUnit):N0} {dLabel}"
            : "—";
        MinDistGapLabel.Text = sum.MinDistanceBetweenFillsKm.HasValue
            ? $"{UnitConverter.FromKm(sum.MinDistanceBetweenFillsKm.Value, s.DistanceUnit):N0} {dLabel}"
            : "—";
        MaxDaysGapLabel.Text = sum.MaxDaysBetweenFills.HasValue ? $"{sum.MaxDaysBetweenFills.Value} d" : "—";
        MinDaysGapLabel.Text = sum.MinDaysBetweenFills.HasValue ? $"{sum.MinDaysBetweenFills.Value} d" : "—";

        TopStationLabel.Text = !string.IsNullOrWhiteSpace(sum.TopStationName) ? $"{sum.TopStationName} ({sum.TopStationVisits}×)" : "—";
        TopVendorLabel.Text = !string.IsNullOrWhiteSpace(sum.TopVendorName) ? $"{sum.TopVendorName} ({sum.TopVendorVisits}×)" : "—";

        var evalRems = ReminderEvaluator.EvaluateAll(reminders, sum.LatestOdometerKm ?? vehicle.InitialOdometerKm, DateTime.UtcNow, s.DistanceUnit, s.ReminderDueSoonKm, s.ReminderDueSoonDays, sum.AvgDailyKm);
        var overdueR = evalRems.Count(r => r.Status == ReminderStatus.Overdue);
        var soonR = evalRems.Count(r => r.Status == ReminderStatus.DueSoon);
        RemHealthLabel.Text = evalRems.Count == 0
            ? "None set"
            : $"{evalRems.Count} ({overdueR} late, {soonR} soon)";
        var urgentEst = evalRems.Where(r => r.Status != ReminderStatus.Ok).Sum(r => r.Reminder.EstimatedCost ?? 0);
        RemEstCostLabel.Text = urgentEst > 0 ? MoneyInt(urgentEst) : "—";

        var nowLocal = DateTime.Now;
        var thisMonth = new DateTime(nowLocal.Year, nowLocal.Month, 1);
        var distSource = vehicle.IsBiFuel
            ? fuel.Where(f => (f.TankNumber <= 0 ? 1 : f.TankNumber) == 1).ToList()
            : fuel;
        var distBars = new List<(string, double)>();
        for (int i = 5; i >= 0; i--)
        {
            var ms = thisMonth.AddMonths(-i);
            var me = ms.AddMonths(1);
            var km = distSource
                .Where(f => f.OccurredAtUtc.ToLocalTime() >= ms && f.OccurredAtUtc.ToLocalTime() < me)
                .Sum(f => f.ComputedDistanceKm ?? 0);
            distBars.Add((ms.ToString("MMM"), UnitConverter.FromKm(km, s.DistanceUnit)));
        }
        DistChartTitle.Text = $"Monthly Distance Driven ({dLabel})";
        _distBarDraw.Bars = distBars;
        _distBarDraw.TextColor = textCol;
        _distBarDraw.ValueTextColor = valueTextCol;
        _distBarDraw.GridColor = gridCol;
        DistBarView.Invalidate();
    }

    private void UpdateTabUi()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, idx) in new[] { (BtnFillUps, 0), (BtnCosts, 1), (BtnDriving, 2) })
        {
            var sel = _tab == idx;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }

        FillUpsStack.IsVisible = _tab == 0;
        CostsStack.IsVisible = _tab == 1;
        DrivingStack.IsVisible = _tab == 2;
    }

    private void OnTabClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var t))
        {
            _tab = t;
            UpdateTabUi();
        }
    }
}
