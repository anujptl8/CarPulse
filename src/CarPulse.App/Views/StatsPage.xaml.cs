using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

[QueryProperty(nameof(InitialTab), "tab")]
public partial class StatsPage : ContentPage
{
    private readonly AppStateService _state;
    private int _tab;

    public string InitialTab { get; set; } = string.Empty;

    public StatsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        UpdateTabUi();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (int.TryParse(InitialTab, out var t))
        {
            _tab = t == 1 ? 1 : 0;
            InitialTab = string.Empty;
        }
        UpdateTabUi();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var fuel = await _state.Database.GetFuelEntriesAsync(vehicle.Id);
        var exp = await _state.Database.GetExpensesAsync(vehicle.Id);
        var trips = await _state.Database.GetTripsAsync(vehicle.Id);
        var s = _state.Settings;
        var cur = s.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(s.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(s.VolumeUnit);
        var decFmt = s.ShowThreeDecimals ? "0.###" : "0.##";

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

        AvgEffCaption.Text = sum.IsEstimatedAverage
            ? "Estimated Avg Consumption (from partial fills)"
            : "Average Fuel Consumption";
        AvgEffLabel.Text = sum.IsEstimatedAverage && sum.WeightedAvgKmPerLiter.HasValue
            ? $"~ {UnitConverter.FormatEfficiency(sum.WeightedAvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals)}"
            : UnitConverter.FormatEfficiency(sum.WeightedAvgKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        BestEffLabel.Text = UnitConverter.FormatEfficiency(sum.BestKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);
        WorstEffLabel.Text = UnitConverter.FormatEfficiency(sum.WorstKmPerLiter, s.EfficiencyUnit, s.ShowThreeDecimals);

        // Costs
        CostPerDistCaption.Text = $"Avg cost / {dLabel}";
        CostPerDistLabel.Text = sum.TotalCostPerKm.HasValue
            ? $"{cur}{UnitConverter.ConvertCostPerKmToDisplay(sum.TotalCostPerKm.Value, s.DistanceUnit):0.00}"
            : "—";
        FuelOnlyCostPerDistLabel.Text = sum.FuelCostPerKm.HasValue
            ? $"Fuel only: {cur}{UnitConverter.ConvertCostPerKmToDisplay(sum.FuelCostPerKm.Value, s.DistanceUnit):0.00}"
            : "Fuel only: —";
        ExpenseCountLabel.Text = sum.ExpenseCount.ToString();
        FillCountSubLabel.Text = $"{sum.FillUpCount} fill-ups";

        string Money(double v) => $"{cur}{v:N2}";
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
    }

    private void UpdateTabUi()
    {
        var activeBg = Color.FromArgb("#0D9488");
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var idleBg = isDark ? Color.FromArgb("#19253D") : Color.FromArgb("#E2E8F0");
        var idleFg = isDark ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#0F172A");

        BtnFillUps.BackgroundColor = _tab == 0 ? activeBg : idleBg;
        BtnFillUps.TextColor = _tab == 0 ? Colors.White : idleFg;
        BtnCosts.BackgroundColor = _tab == 1 ? activeBg : idleBg;
        BtnCosts.TextColor = _tab == 1 ? Colors.White : idleFg;

        FillUpsStack.IsVisible = _tab == 0;
        CostsStack.IsVisible = _tab == 1;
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
