using System.Collections.ObjectModel;
using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.App.ViewModels;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class ServiceLogPage : ContentPage
{
    private readonly AppStateService _state;
    private readonly ObservableCollection<ExpenseListItem> _items = [];
    private string _filter = "All";
    private DashboardPeriod _period = DashboardPeriod.AllTime;
    private bool _subscribed;
    private int _loadVersion;
    private CancellationTokenSource? _searchCts;

    public ServiceLogPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        ExpensesList.ItemsSource = _items;
        UpdateFilterButtons();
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
        UpdateFilterButtons();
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

    private async Task LoadAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var settings = _state.Settings;
        var cur = settings.CurrencySymbol;
        var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);

        var cats = (await _state.Database.GetCategoriesAsync()).ToDictionary(c => c.Id);
        var all = await _state.Database.GetExpensesAsync(vehicle.Id);
        if (version != _loadVersion) return;

        var (startUtc, _, _) = DashboardAggregator.GetPeriodBoundsUtc(_period, DateTime.Now);

        IEnumerable<ExpenseEntry> query = _filter switch
        {
            "Service" => all.Where(e => e.Group == ExpenseGroup.Service),
            "Part" => all.Where(e => e.Group == ExpenseGroup.Part),
            "Upgrade" => all.Where(e => e.Group == ExpenseGroup.Upgrade),
            "Other" => all.Where(e => e.Group == ExpenseGroup.Other),
            _ => all
        };
        if (startUtc.HasValue) query = query.Where(e => e.OccurredAtUtc >= startUtc.Value);

        var q = SearchInput.Text?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(q))
        {
            query = query.Where(e =>
                (e.Title ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.CategoryName ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.VendorName ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.PartBrand ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.Notes ?? "").Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = query.ToList();
        CountLabel.Text = $"{filtered.Count} {(filtered.Count == 1 ? "record" : "records")}";
        TotalLabel.Text = $"{cur}{filtered.Sum(e => e.TotalCost):N0}";

        _items.Clear();
        foreach (var e in filtered)
        {
            var icon = cats.TryGetValue(e.CategoryId, out var cat) ? cat.IconGlyph : "🔧";
            var subParts = new List<string> { e.OccurredAtUtc.ToLocalTime().ToString(settings.DateFormat) };
            if (!string.IsNullOrWhiteSpace(e.CategoryName)) subParts.Add(e.CategoryName);
            if (e.OdometerKm.HasValue) subParts.Add($"{UnitConverter.FromKm(e.OdometerKm.Value, settings.DistanceUnit):N0} {dLabel}");

            var metaParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(e.VendorName)) metaParts.Add(e.VendorName);
            if (!string.IsNullOrWhiteSpace(e.PartBrand)) metaParts.Add(e.PartBrand);
            if (e.WarrantyExpiryUtc.HasValue) metaParts.Add($"Warranty till {e.WarrantyExpiryUtc.Value.ToLocalTime():MMM yyyy}");

            var (gLabel, gColor) = e.Group switch
            {
                ExpenseGroup.Part => ("Part", Color.FromArgb("#0284C7")),
                ExpenseGroup.Upgrade => ("Mod", Color.FromArgb("#9333EA")),
                ExpenseGroup.Other => ("Other", Color.FromArgb("#D97706")),
                _ => ("Service", Color.FromArgb("#0D9488"))
            };

            _items.Add(new ExpenseListItem
            {
                Id = e.Id,
                IconGlyph = icon,
                Title = string.IsNullOrWhiteSpace(e.Title) ? e.CategoryName : e.Title,
                Subtitle = string.Join(" · ", subParts),
                CostText = $"{cur}{e.TotalCost:N0}",
                MetaText = string.Join(" · ", metaParts),
                GroupLabel = gLabel,
                GroupColor = gColor
            });
        }
    }

    private void UpdateFilterButtons()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var activeBg = isDark ? Color.FromArgb("#00D4B6") : Color.FromArgb("#0F766E");
        var activeFg = isDark ? Color.FromArgb("#041E1D") : Colors.White;
        var idleBg = isDark ? Color.FromArgb("#243550") : Color.FromArgb("#DCE6F4");
        var idleBorder = isDark ? Color.FromArgb("#4A658A") : Color.FromArgb("#8BA0BE");
        var idleFg = isDark ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0B1324");

        foreach (var (btn, key) in new[] { (BtnAll, "All"), (BtnService, "Service"), (BtnPart, "Part"), (BtnUpgrade, "Upgrade"), (BtnOther, "Other") })
        {
            var sel = _filter == key;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }
    }

    private void UpdateFilterIconState()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var hasFilter = _period != DashboardPeriod.AllTime || !string.IsNullOrWhiteSpace(SearchInput.Text);
        var active = FilterPanel.IsVisible || hasFilter;
        FilterToggleBtn.BackgroundColor = active
            ? Color.FromArgb("#0F766E")
            : (isDark ? Color.FromArgb("#243B5A") : Color.FromArgb("#1E293B"));
        FilterToggleBtn.BorderColor = active
            ? Color.FromArgb("#5EEAD4")
            : (isDark ? Color.FromArgb("#5A7CA6") : Color.FromArgb("#475569"));
    }

    private async void OnToggleFilterClicked(object? sender, EventArgs e)
    {
        if (FilterPanel.IsVisible) FilterPanel.IsVisible = false;
        else await MotionHelper.CrossfadeAsync(FilterPanel);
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

    private async void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string key)
        {
            _filter = key;
            UpdateFilterButtons();
            await LoadAsync();
        }
    }

    private async void OnAddClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ExpenseEditorPage));

    private async void OnFabClicked(object? sender, EventArgs e)
    {
        await MotionHelper.PulseFabAsync(FabBtn);
        await QuickAddSheet.OpenAsync();
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is ExpenseListItem item)
        {
            ExpensesList.SelectedItem = null;
            await Shell.Current.GoToAsync($"{nameof(ExpenseEditorPage)}?id={Uri.EscapeDataString(item.Id)}");
        }
    }
}
