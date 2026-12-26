using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class DashboardPage : ContentPage
{
    private readonly AppStateService _state;
    private readonly AppUpdateCoordinator _updater;
    private DashboardPeriod _period = DashboardPeriod.AllTime;
    private bool _animatedOnce;
    private bool _subscribed;
    private CancellationTokenSource? _toastCts;

    private readonly SimpleLineChartDrawable _effDrawable = new() { LineColor = Color.FromArgb("#00D4B6") };
    private readonly SimpleLineChartDrawable _priceDrawable = new() { LineColor = Color.FromArgb("#38BDF8"), ValueFormat = "0.#" };
    private readonly MonthlySpendBarDrawable _spendDrawable = new() { FuelColor = Color.FromArgb("#00D4B6") };

    public DashboardPage(AppStateService state, AppUpdateCoordinator updater)
    {
        InitializeComponent();
        _state = state;
        _updater = updater;
        EffChartView.Drawable = _effDrawable;
        PriceChartView.Drawable = _priceDrawable;
        SpendChartView.Drawable = _spendDrawable;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_subscribed)
        {
            _subscribed = true;
            _state.DataChanged += OnDataChanged;
            _updater.UpdateStateChanged += OnUpdateStateChanged;
            _updater.ToastRequested += OnToastRequested;
        }
        RefreshUpdateBanner();
        PeriodBar.RefreshThemeColors();
        if (!_animatedOnce)
            RootStack.Opacity = 0;
        await LoadAsync();
        if (!_animatedOnce)
        {
            _animatedOnce = true;
            RootStack.Opacity = 1;
            await MotionHelper.AnimateEntranceAsync(RootStack);
        }
        _ = CheckForAppUpdateAsync();
    }

    private void OnUpdateStateChanged() => MainThread.BeginInvokeOnMainThread(RefreshUpdateBanner);

    private void OnToastRequested(string message, int durationMs) =>
        MainThread.BeginInvokeOnMainThread(() => _ = ShowToastAsync(message, durationMs));

    private void RefreshUpdateBanner()
    {
        var show = _updater.ShouldShowBanner && _updater.AvailableUpdate != null;
        UpdateBanner.IsVisible = show;
        if (show)
            UpdateBannerText.Text = $"v{AppInfo.Current.VersionString} → v{_updater.AvailableUpdate!.LatestVersion}";
    }

    private async Task ShowToastAsync(string message, int durationMs)
    {
        try { _toastCts?.Cancel(); } catch { }
        var cts = new CancellationTokenSource();
        _toastCts = cts;
        try
        {
            ToastLabel.Text = message;
            ToastBanner.IsVisible = true;
            await ToastBanner.FadeToAsync(1, 160);
            await Task.Delay(durationMs, cts.Token);
            await ToastBanner.FadeToAsync(0, 220);
            ToastBanner.IsVisible = false;
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_toastCts, cts)) _toastCts = null;
            cts.Dispose();
        }
    }

    private async void OnUpdateBannerUpdateClicked(object? sender, EventArgs e)
    {
        if (Shell.Current != null)
            await Shell.Current.GoToAsync($"{nameof(SettingsPage)}?startUpdate=1");
    }

    private void OnUpdateBannerPostponeClicked(object? sender, EventArgs e) => _updater.PostponeUpdate();

    private async Task CheckForAppUpdateAsync()
    {
        try
        {
            await _updater.MaybeShowPopupAsync(this);
            RefreshUpdateBanner();
        }
        catch { }
    }

    protected override void OnDisappearing()
    {
        if (_subscribed)
        {
            _subscribed = false;
            _state.DataChanged -= OnDataChanged;
            _updater.UpdateStateChanged -= OnUpdateStateChanged;
            _updater.ToastRequested -= OnToastRequested;
        }
        base.OnDisappearing();
    }

    private void OnDataChanged() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        try { await LoadAsync(); } catch { }
    });

    private async Task LoadAsync()
    {
        try
        {
            var vehicle = await _state.EnsureActiveVehicleAsync();
            var settings = _state.Settings;
            var cur = settings.CurrencySymbol;
            var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);
            var vLabel = UnitConverter.VolumeLabel(settings.VolumeUnit);
            var eLabel = UnitConverter.EfficiencyLabel(settings.EfficiencyUnit);

            VehicleNameLabel.Text = vehicle.Name;
            var subParts = new List<string>();
            if (vehicle.Year.HasValue) subParts.Add(vehicle.Year.Value.ToString());
            if (!string.IsNullOrWhiteSpace(vehicle.Make)) subParts.Add(vehicle.Make);
            if (!string.IsNullOrWhiteSpace(vehicle.Model)) subParts.Add(vehicle.Model);
            if (!string.IsNullOrWhiteSpace(vehicle.Variant)) subParts.Add(vehicle.Variant);
            subParts.Add(vehicle.PrimaryFuelType.ToString());
            if (!string.IsNullOrWhiteSpace(vehicle.Transmission)) subParts.Add(vehicle.Transmission);
            if (!string.IsNullOrWhiteSpace(vehicle.PlateNumber)) subParts.Add(vehicle.PlateNumber);
            VehicleSubtitleLabel.Text = string.Join(" · ", subParts);

            var fuel = await _state.Database.GetFuelEntriesAsync(vehicle.Id);
            var expenses = await _state.Database.GetExpensesAsync(vehicle.Id);
            var trips = await _state.Database.GetTripsAsync(vehicle.Id);
            var reminders = await _state.Database.GetRemindersAsync(vehicle.Id);

            var summary = DashboardAggregator.Build(vehicle, fuel, expenses, _period, DateTime.UtcNow, trips);
            var threeDec = settings.ShowThreeDecimals;

            HeroEffLabel.Text = summary.IsEstimatedAverage && summary.WeightedAvgKmPerLiter.HasValue
                ? $"~ {UnitConverter.FormatEfficiency(summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit, threeDec)}"
                : UnitConverter.FormatEfficiency(summary.LatestKmPerLiter ?? summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit, threeDec);
            AvgEffLabel.Text = UnitConverter.FormatEfficiency(summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit, threeDec);
            BestEffLabel.Text = UnitConverter.FormatEfficiency(summary.BestKmPerLiter, settings.EfficiencyUnit, threeDec);
            WorstEffLabel.Text = UnitConverter.FormatEfficiency(summary.WorstKmPerLiter, settings.EfficiencyUnit, threeDec);

            if (summary.IsEstimatedAverage)
            {
                EffTrendLabel.Text = "Est. partial fills";
                EffTrendLabel.TextColor = Color.FromArgb("#7DD3FC");
            }
            else if (summary.LatestKmPerLiter.HasValue && summary.WeightedAvgKmPerLiter.HasValue)
            {
                var lat = UnitConverter.ConvertEfficiencyFromKmPerLiter(summary.LatestKmPerLiter, settings.EfficiencyUnit)!.Value;
                var avg = UnitConverter.ConvertEfficiencyFromKmPerLiter(summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit)!.Value;
                var diff = lat - avg;
                var isBetter = UnitConverter.LowerIsBetter(settings.EfficiencyUnit) ? diff <= 0 : diff >= 0;
                EffTrendLabel.Text = $"{(diff >= 0 ? "▲" : "▼")} {Math.Abs(diff):0.0#} vs avg";
                EffTrendLabel.TextColor = isBetter ? Color.FromArgb("#6EE7B7") : Color.FromArgb("#FCD34D");
            }
            else
            {
                EffTrendLabel.Text = "Log 2 fills";
                EffTrendLabel.TextColor = Color.FromArgb("#E2E8F0");
            }

            TotalSpendLabel.Text = $"{cur}{summary.TotalSpend:N0}";
            if (_period != DashboardPeriod.AllTime && summary.PreviousPeriodSpend.HasValue)
            {
                var prevLabel = _period == DashboardPeriod.ThisMonth ? "Prev mo" : "Prev period";
                SpendSplitLabel.Text = $"{prevLabel}: {cur}{summary.PreviousPeriodSpend.Value:N0}";
            }
            else
                SpendSplitLabel.Text = $"Fuel {cur}{summary.TotalFuelCost:N0} · Other {cur}{summary.TotalServiceCost + summary.TotalPartsCost + summary.TotalUpgradeCost + summary.TotalOtherCost:N0}";

            TotalCostPerKmLabel.Text = summary.TotalCostPerKm.HasValue
                ? $"{cur}{UnitConverter.ConvertCostPerKmToDisplay(summary.TotalCostPerKm.Value, settings.DistanceUnit):0.00}/{dLabel}"
                : "—";
            FuelCostPerKmLabel.Text = summary.FuelCostPerKm.HasValue
                ? $"Fuel: {cur}{UnitConverter.ConvertCostPerKmToDisplay(summary.FuelCostPerKm.Value, settings.DistanceUnit):0.00}/{dLabel}"
                : "Fuel: —";

            DistanceLabel.Text = $"{UnitConverter.FromKm(summary.DistanceDrivenKm, settings.DistanceUnit):N0} {dLabel}";
            OdometerLabel.Text = summary.LatestOdometerKm.HasValue
                ? $"Odo: {UnitConverter.FromKm(summary.LatestOdometerKm.Value, settings.DistanceUnit):N0} {dLabel}"
                : "Odo: —";

            if (summary.LastFillUp != null)
            {
                var decFmt = settings.ShowThreeDecimals ? "0.###" : "0.##";
                var volDisp = UnitConverter.FromLiters(summary.LastFillUp.VolumeLiters, settings.VolumeUnit);
                var priceDisp = UnitConverter.ConvertPricePerLiterToDisplay(summary.LastFillUp.PricePerLiter, settings.VolumeUnit);
                var arrow = summary.LastPriceDeltaPerLiter switch { < -0.01 => " ↓", > 0.01 => " ↑", _ => "" };
                LastRefuelLabel.Text = $"{volDisp.ToString(decFmt)} {vLabel}";
                LastRefuelSubLabel.Text = $"{cur}{priceDisp.ToString(decFmt)}/{vLabel}{arrow} · {(summary.DaysSinceLastFillUp == 0 ? "today" : $"{summary.DaysSinceLastFillUp}d ago")}";
            }
            else
            {
                LastRefuelLabel.Text = "No logs";
                LastRefuelSubLabel.Text = "Tap +";
            }

            var evals = ReminderEvaluator.EvaluateAll(
                reminders, summary.LatestOdometerKm ?? vehicle.InitialOdometerKm,
                DateTime.UtcNow, settings.DistanceUnit,
                settings.ReminderDueSoonKm, settings.ReminderDueSoonDays,
                summary.AvgDailyKm);
            RemindersStack.Children.Clear();
            var shown = evals.Take(3).ToList();
            RemindersCard.IsVisible = shown.Count > 0;
            var isDarkRem = Application.Current?.RequestedTheme == AppTheme.Dark;
            var mutedRemCol = isDarkRem ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
            foreach (var r in shown)
            {
                var color = r.Status switch
                {
                    ReminderStatus.Overdue => isDarkRem ? Color.FromArgb("#FB7185") : Color.FromArgb("#BE123C"),
                    ReminderStatus.DueSoon => isDarkRem ? Color.FromArgb("#FBBF24") : Color.FromArgb("#B45309"),
                    _ => isDarkRem ? Color.FromArgb("#34D399") : Color.FromArgb("#047857")
                };
                var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
                var left = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
                left.Add(new Label { Text = r.Reminder.Title, FontFamily = "OpenSansSemibold", FontSize = 13 });
                if (!string.IsNullOrWhiteSpace(r.PredictionText))
                    left.Add(new Label { Text = r.PredictionText, FontSize = 11, TextColor = mutedRemCol });
                row.Add(left, 0, 0);
                row.Add(new Label { Text = r.StatusText, FontSize = 12, FontFamily = "OpenSansSemibold", TextColor = color, VerticalOptions = LayoutOptions.Center }, 1, 0);
                RemindersStack.Children.Add(row);
            }

            BiFuelCard.IsVisible = vehicle.IsBiFuel;
            if (vehicle.IsBiFuel)
            {
                var t1 = DashboardAggregator.Build(vehicle, fuel.Where(f => f.TankNumber != 2), [], _period, DateTime.UtcNow);
                var t2 = DashboardAggregator.Build(vehicle, fuel.Where(f => f.TankNumber == 2), [], _period, DateTime.UtcNow);
                Tank1TitleLabel.Text = $"Tank 1 · {vehicle.PrimaryFuelType}";
                Tank1EffLabel.Text = UnitConverter.FormatEfficiency(t1.WeightedAvgKmPerLiter, settings.EfficiencyUnit);
                Tank1SpendLabel.Text = $"{t1.FillUpCount} fills · {cur}{t1.TotalFuelCost:N0}";
                Tank2TitleLabel.Text = $"Tank 2 · {vehicle.SecondaryFuelType?.ToString() ?? "Secondary"}";
                Tank2EffLabel.Text = UnitConverter.FormatEfficiency(t2.WeightedAvgKmPerLiter, settings.EfficiencyUnit);
                Tank2SpendLabel.Text = $"{t2.FillUpCount} fills · {cur}{t2.TotalFuelCost:N0}";
            }

            var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
            var textCol = isDark ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
            var valueTextCol = isDark ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#0B1324");
            var gridCol = isDark ? Color.FromArgb("#22324C") : Color.FromArgb("#DCE5F2");

            var estSuffix = summary.IsEfficiencySeriesEstimated ? " · Est." : string.Empty;
            EffChartTitle.Text = vehicle.IsBiFuel
                ? $"Efficiency Trend (Tank 1 · {eLabel}{estSuffix})"
                : $"Efficiency Trend ({eLabel}{estSuffix})";
            _effDrawable.Points = summary.EfficiencySeries
                .Select(p => new ChartPoint(p.DateLocal, p.Label, UnitConverter.ConvertEfficiencyFromKmPerLiter(p.Value, settings.EfficiencyUnit) ?? 0))
                .ToList();
            _effDrawable.AverageLineValue = UnitConverter.ConvertEfficiencyFromKmPerLiter(summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit);
            _effDrawable.EmptyText = "Log 2+ refills to plot efficiency";
            _effDrawable.TextColor = textCol;
            _effDrawable.ValueTextColor = valueTextCol;
            _effDrawable.GridColor = gridCol;
            EffChartView.Invalidate();

            PriceChartTitle.Text = vehicle.IsBiFuel
                ? $"Fuel Price Trend (Tank 1 · {cur}/{vLabel})"
                : $"Fuel Price Trend ({cur}/{vLabel})";
            _priceDrawable.Points = summary.PriceSeries
                .Select(p => new ChartPoint(p.DateLocal, p.Label, UnitConverter.ConvertPricePerLiterToDisplay(p.Value, settings.VolumeUnit)))
                .ToList();
            _priceDrawable.TextColor = textCol;
            _priceDrawable.ValueTextColor = valueTextCol;
            _priceDrawable.GridColor = gridCol;
            PriceChartView.Invalidate();

            _spendDrawable.Bars = summary.MonthlySpendSeries;
            _spendDrawable.TextColor = textCol;
            _spendDrawable.ValueTextColor = valueTextCol;
            _spendDrawable.GridColor = gridCol;
            SpendChartView.Invalidate();
        }
        finally
        {
            RefreshControl.IsRefreshing = false;
        }
    }

    private async void OnPeriodChanged(object? sender, DashboardPeriod period)
    {
        _period = period;
        await LoadAsync();
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
    private async void OnFabClicked(object? sender, EventArgs e)
    {
        await MotionHelper.PulseFabAsync(FabBtn);
        await QuickAddSheet.OpenAsync();
    }
    private async void OnSwitchVehicleTapped(object? sender, TappedEventArgs e)
    {
        var vehicles = await _state.Database.GetVehiclesAsync();
        var active = _state.ActiveVehicle ?? await _state.EnsureActiveVehicleAsync();
        const string manageOption = "+ Open My Garage";

        var labels = vehicles.Select(v =>
        {
            var prefix = v.Id == active.Id ? "✓ " : string.Empty;
            var meta = string.Join(" · ", new[] { v.PrimaryFuelType.ToString(), v.PlateNumber }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return $"{prefix}{v.Name}" + (string.IsNullOrWhiteSpace(meta) ? string.Empty : $" ({meta})");
        }).ToList();
        labels.Add(manageOption);

        var picked = await DisplayActionSheetAsync("Switch Vehicle", "Cancel", null, [.. labels]);
        if (string.IsNullOrWhiteSpace(picked) || picked == "Cancel") return;

        if (picked == manageOption)
        {
            await Shell.Current.GoToAsync(nameof(VehiclesPage));
            return;
        }

        var idx = labels.IndexOf(picked);
        if (idx >= 0 && idx < vehicles.Count && vehicles[idx].Id != active.Id)
        {
            _state.SetActiveVehicle(vehicles[idx]);
        }
    }

    private async void OnManageRemindersClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(RemindersPage));
}
