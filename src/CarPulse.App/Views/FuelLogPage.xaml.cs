using System.Collections.ObjectModel;
using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.App.ViewModels;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class FuelLogPage : ContentPage
{
    private readonly AppStateService _state;
    private readonly ObservableCollection<FuelListItem> _items = [];
    private int _tankFilter;
    private string _tagFilter = "All";
    private DashboardPeriod _period = DashboardPeriod.AllTime;
    private bool _subscribed;
    private int _loadVersion;
    private CancellationTokenSource? _searchCts;

    private static readonly string[] FilterTags = ["All", "City", "Highway", "Mixed", "A/C", "Traffic", "Hills"];

    public FuelLogPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        EntriesList.ItemsSource = _items;
        BuildTagChips();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_subscribed)
        {
            _subscribed = true;
            _state.DataChanged += OnDataChanged;
        }
        PeriodBar.RefreshThemeColors();
        BuildTagChips();
        UpdateFilterIconState();
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        if (_subscribed)
        {
            _subscribed = false;
            _state.DataChanged -= OnDataChanged;
        }
        _searchCts?.Cancel();
        base.OnDisappearing();
    }

    private void OnDataChanged() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        try { await LoadAsync(); } catch { }
    });

    private void BuildTagChips()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");
        TagChipsStack.Children.Clear();
        foreach (var tag in FilterTags)
        {
            var sel = string.Equals(_tagFilter, tag, StringComparison.OrdinalIgnoreCase);
            var chip = new Button
            {
                Text = tag,
                FontSize = 11,
                Padding = new Thickness(10, 4),
                MinimumHeightRequest = 32,
                CornerRadius = 12,
                BackgroundColor = sel ? activeBg : idleBg,
                TextColor = sel ? activeFg : idleFg,
                BorderColor = sel ? activeBg : idleBorder,
                BorderWidth = 1
            };
            chip.Clicked += async (_, _) =>
            {
                _tagFilter = tag;
                BuildTagChips();
                UpdateFilterIconState();
                await LoadAsync();
            };
            TagChipsStack.Children.Add(chip);
        }
    }

    private void UpdateFilterIconState()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var hasFilter = _period != DashboardPeriod.AllTime || _tagFilter != "All" || !string.IsNullOrWhiteSpace(SearchInput.Text);
        var active = FiltersPanel.IsVisible || hasFilter;
        FilterToggleBtn.BackgroundColor = active
            ? Color.FromArgb("#0F766E")
            : (isDark ? Color.FromArgb("#243B5A") : Color.FromArgb("#1E293B"));
        FilterToggleBtn.BorderColor = active
            ? Color.FromArgb("#5EEAD4")
            : (isDark ? Color.FromArgb("#5A7CA6") : Color.FromArgb("#475569"));
    }

    private async Task LoadAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var settings = _state.Settings;
        TankFilterGrid.IsVisible = vehicle.IsBiFuel;
        if (vehicle.IsBiFuel)
        {
            BtnTank1.Text = $"Tank 1 ({vehicle.PrimaryFuelType})";
            BtnTank2.Text = $"Tank 2 ({vehicle.SecondaryFuelType?.ToString() ?? "2nd"})";
            UpdateTankButtons();
        }
        else _tankFilter = 0;

        var allEntries = FuelEfficiencyCalculator.Recalculate(await _state.Database.GetFuelEntriesAsync(vehicle.Id));
        if (version != _loadVersion) return;

        var tankFiltered = _tankFilter == 0 ? allEntries : allEntries.Where(e => (e.TankNumber <= 0 ? 1 : e.TankNumber) == _tankFilter).ToList();

        // Shared period cutoff
        var (startUtc, _, _) = DashboardAggregator.GetPeriodBoundsUtc(_period, DateTime.Now);

        var q = SearchInput.Text?.Trim() ?? string.Empty;
        IEnumerable<FuelEntry> filtered = tankFiltered;
        if (startUtc.HasValue) filtered = filtered.Where(e => e.OccurredAtUtc >= startUtc.Value);
        if (_tagFilter != "All") filtered = filtered.Where(e => (e.DrivingTags ?? string.Empty).Contains(_tagFilter, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(q))
        {
            filtered = filtered.Where(e =>
                (e.StationName ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.FuelGrade ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.Notes ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.DrivingTags ?? "").Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        var entries = filtered.ToList();
        var cur = settings.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(settings.VolumeUnit);

        // Compute efficiency from the intact tank chain (never mix Tank 1 and Tank 2 on bi-fuel vehicles).
        var effSource = (vehicle.IsBiFuel && _tankFilter == 0)
            ? entries.Where(e => (e.TankNumber <= 0 ? 1 : e.TankNumber) == 1).ToList()
            : entries;
        var tagSource = (vehicle.IsBiFuel && _tankFilter == 0)
            ? tankFiltered.Where(e => (e.TankNumber <= 0 ? 1 : e.TankNumber) == 1).ToList()
            : tankFiltered;

        double? avgKmPerL = null;
        bool isEst = false;
        var validSpans = effSource
            .Where(e => e.ComputedKmPerLiter is > 0 && e.ComputedSpanDistanceKm is > 0 && e.ComputedSpanVolumeLiters is > 0)
            .ToList();
        if (validSpans.Count > 0)
        {
            var sd = validSpans.Sum(e => e.ComputedSpanDistanceKm!.Value);
            var sv = validSpans.Sum(e => e.ComputedSpanVolumeLiters!.Value);
            if (sv > 0) avgKmPerL = sd / sv;
        }
        else if (_tagFilter == "All" && string.IsNullOrWhiteSpace(q))
        {
            var chainSum = DashboardAggregator.Build(vehicle, tagSource, [], _period, DateTime.UtcNow);
            avgKmPerL = chainSum.WeightedAvgKmPerLiter;
            isEst = chainSum.IsEstimatedAverage;
        }

        AvgLabel.Text = isEst && avgKmPerL.HasValue
            ? $"~{UnitConverter.FormatEfficiency(avgKmPerL, settings.EfficiencyUnit, settings.ShowThreeDecimals)}"
            : UnitConverter.FormatEfficiency(avgKmPerL, settings.EfficiencyUnit, settings.ShowThreeDecimals);
        CountLabel.Text = entries.Count.ToString();
        TotalLabel.Text = $"{cur}{entries.Sum(e => e.TotalCost):N0}";

        // City vs Highway / Driving Tag mileage comparison card
        var tagStats = ConditionAnalytics.ComputeByTag(tagSource);
        var hasTaggedEntries = tagSource.Any(e => !string.IsNullOrWhiteSpace(e.DrivingTags));
        TagStatsCard.IsVisible = tagStats.Count > 0 || hasTaggedEntries;
        TagStatsStack.Children.Clear();
        if (tagStats.Count > 0)
        {
            foreach (var st in tagStats)
            {
                TagStatsStack.Children.Add(new Border
                {
                    BackgroundColor = Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#172338") : Color.FromArgb("#E8EEF7"),
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                    Padding = new Thickness(10, 5),
                    Content = new Label
                    {
                        Text = $"{st.Tag}: {UnitConverter.FormatEfficiency(st.AvgKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals)} ({st.Count})",
                        FontSize = 11.5,
                        FontFamily = "OpenSansSemibold"
                    }
                });
            }
        }
        else if (hasTaggedEntries)
        {
            TagStatsStack.Children.Add(new Label
            {
                Text = "Tag mileage appears after 2 full-tank fills.",
                FontSize = 11,
                TextColor = Color.FromArgb("#94A3B8")
            });
        }

        var forwardEffMap = FuelEfficiencyCalculator.ComputeForwardEfficiencyByEntryId(allEntries);

        _items.Clear();
        var decFmt = settings.ShowThreeDecimals ? "0.###" : "0.##";
        string lastMonth = string.Empty;
        foreach (var e in entries)
        {
            var local = e.OccurredAtUtc.ToLocalTime();
            var monthKey = local.ToString("MMMM yyyy");
            var monthHeader = monthKey != lastMonth ? monthKey : string.Empty;
            lastMonth = monthKey;

            var odo = UnitConverter.FromKm(e.OdometerKm, settings.DistanceUnit);
            var vol = UnitConverter.FromLiters(e.VolumeLiters, settings.VolumeUnit);
            var price = UnitConverter.ConvertPricePerLiterToDisplay(e.PricePerLiter, settings.VolumeUnit);

            forwardEffMap.TryGetValue(e.Id, out var fwd);
            string badge; Color bg;
            if (fwd == null || fwd.IsLatest)
            {
                badge = "Latest fill";
                bg = Color.FromArgb("#475569");
            }
            else if (fwd.IsChainBreakBeforeNext)
            {
                badge = "Missed next fill";
                bg = Color.FromArgb("#D97706");
            }
            else if (fwd.KmPerLiter.HasValue)
            {
                badge = UnitConverter.FormatEfficiency(fwd.KmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals);
                bg = Color.FromArgb("#0D9488");
            }
            else
            {
                badge = "—";
                bg = Color.FromArgb("#475569");
            }

            var metaParts = new List<string>();
            if (vehicle.IsBiFuel) metaParts.Add($"Tank {e.TankNumber}");
            if (!string.IsNullOrWhiteSpace(e.StationName)) metaParts.Add(e.StationName);
            if (!string.IsNullOrWhiteSpace(e.FuelGrade)) metaParts.Add(e.FuelGrade);
            if (!string.IsNullOrWhiteSpace(e.DrivingTags)) metaParts.Add(e.DrivingTags);
            if (!string.IsNullOrWhiteSpace(e.Notes)) metaParts.Add(e.Notes);

            var distText = fwd?.DistanceKm is > 0
                ? $"→ +{UnitConverter.FromKm(fwd.DistanceKm.Value, settings.DistanceUnit):0.#} {dLabel}"
                : string.Empty;

            _items.Add(new FuelListItem
            {
                Id = e.Id,
                MonthHeader = monthHeader,
                DateText = $"{local.ToString(settings.DateFormat)} · {local:HH:mm}",
                OdometerText = $"Odo {odo:N0} {dLabel}",
                VolumeAndPriceText = $"{vol.ToString(decFmt)} {vLabel} → {cur}{price.ToString(decFmt)}/{vLabel}",
                TotalCostText = $"{cur}{e.TotalCost:N2}",
                BadgeText = badge,
                BadgeBgColor = bg,
                BadgeTextColor = Colors.White,
                DistanceText = distText,
                MetaText = string.Join(" · ", metaParts)
            });
        }
    }

    private void UpdateTankButtons()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, t) in new[] { (BtnTankAll, 0), (BtnTank1, 1), (BtnTank2, 2) })
        {
            var sel = _tankFilter == t;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }
    }

    private async void OnToggleFiltersClicked(object? sender, EventArgs e)
    {
        if (FiltersPanel.IsVisible)
            FiltersPanel.IsVisible = false;
        else
            await MotionHelper.CrossfadeAsync(FiltersPanel);
        UpdateFilterIconState();
    }

    private async void OnPeriodChanged(object? sender, DashboardPeriod period)
    {
        _period = period;
        UpdateFilterIconState();
        await LoadAsync();
    }

    private async void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        UpdateFilterIconState();
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        try
        {
            await Task.Delay(180, cts.Token);
            await LoadAsync();
        }
        catch (OperationCanceledException) { }
    }

    private async void OnTankFilterClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var t))
        {
            _tankFilter = t;
            UpdateTankButtons();
            await LoadAsync();
        }
    }

    private async void OnAddClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(FuelEntryEditorPage));

    private async void OnFabClicked(object? sender, EventArgs e)
    {
        await MotionHelper.PulseFabAsync(FabBtn);
        await QuickAddSheet.OpenAsync();
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is FuelListItem item)
        {
            EntriesList.SelectedItem = null;
            await Shell.Current.GoToAsync($"{nameof(FuelEntryEditorPage)}?id={Uri.EscapeDataString(item.Id)}");
        }
    }
}
