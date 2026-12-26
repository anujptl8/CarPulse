using System.Collections.ObjectModel;
using CarPulse.App.Services;
using CarPulse.App.ViewModels;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class TimelinePage : ContentPage
{
    private readonly AppStateService _state;
    private readonly ObservableCollection<TimelineListItem> _shown = [];
    private List<TimelineListItem> _all = [];
    private string _filter = "All";
    private bool _subscribed;
    private int _loadVersion;

    public TimelinePage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        FeedList.ItemsSource = _shown;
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
        UpdateFilterButtons();
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        if (_subscribed)
        {
            _subscribed = false;
            _state.DataChanged -= OnDataChanged;
        }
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
        var vLabel = UnitConverter.VolumeLabel(settings.VolumeUnit);

        var fuel = FuelEfficiencyCalculator.Recalculate(await _state.Database.GetFuelEntriesAsync(vehicle.Id));
        var expenses = await _state.Database.GetExpensesAsync(vehicle.Id);
        var cats = (await _state.Database.GetCategoriesAsync()).ToDictionary(c => c.Id);
        if (version != _loadVersion) return;

        var merged = new List<TimelineListItem>();

        var decFmt = settings.ShowThreeDecimals ? "0.###" : "0.##";
        foreach (var f in fuel)
        {
            var vol = UnitConverter.FromLiters(f.VolumeLiters, settings.VolumeUnit);
            var odo = UnitConverter.FromKm(f.OdometerKm, settings.DistanceUnit);
            var sub = $"{f.OccurredAtUtc.ToLocalTime().ToString(settings.DateFormat)} · {f.OccurredAtUtc.ToLocalTime():HH:mm} · {odo:N0} {dLabel}";
            if (!string.IsNullOrWhiteSpace(f.StationName)) sub += $" · {f.StationName}";
            if (!string.IsNullOrWhiteSpace(f.Notes)) sub += $" · {f.Notes}";

            var sec = f.IsChainBreak ? "Reset"
                : f.IsEfficiencyPending ? "Partial"
                : f.ComputedKmPerLiter.HasValue ? UnitConverter.FormatEfficiency(f.ComputedKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals)
                : "Baseline";

            merged.Add(new TimelineListItem
            {
                Id = f.Id,
                Kind = TimelineItemKind.Fuel,
                OccurredAtUtc = f.OccurredAtUtc,
                IconGlyph = "⛽",
                Title = $"Refuel · {vol.ToString(decFmt)} {vLabel}",
                Subtitle = sub,
                PrimaryValue = $"{cur}{f.TotalCost:N0}",
                SecondaryValue = sec,
                AccentColor = Color.FromArgb("#0D9488")
            });
        }

        foreach (var e in expenses)
        {
            var icon = cats.TryGetValue(e.CategoryId, out var cat) ? cat.IconGlyph : "🔧";
            var sub = $"{e.OccurredAtUtc.ToLocalTime().ToString(settings.DateFormat)} · {e.CategoryName}";
            if (e.OdometerKm.HasValue) sub += $" · {UnitConverter.FromKm(e.OdometerKm.Value, settings.DistanceUnit):N0} {dLabel}";
            if (!string.IsNullOrWhiteSpace(e.VendorName)) sub += $" · {e.VendorName}";
            if (!string.IsNullOrWhiteSpace(e.Notes)) sub += $" · {e.Notes}";

            var (kind, color) = e.Group switch
            {
                ExpenseGroup.Part => (TimelineItemKind.Part, Color.FromArgb("#0284C7")),
                ExpenseGroup.Upgrade => (TimelineItemKind.Upgrade, Color.FromArgb("#9333EA")),
                ExpenseGroup.Other => (TimelineItemKind.Other, Color.FromArgb("#D97706")),
                _ => (TimelineItemKind.Service, Color.FromArgb("#6366F1"))
            };

            merged.Add(new TimelineListItem
            {
                Id = e.Id,
                Kind = kind,
                OccurredAtUtc = e.OccurredAtUtc,
                IconGlyph = icon,
                Title = string.IsNullOrWhiteSpace(e.Title) ? e.CategoryName : e.Title,
                Subtitle = sub,
                PrimaryValue = $"{cur}{e.TotalCost:N0}",
                SecondaryValue = e.Group.ToString(),
                AccentColor = color
            });
        }

        _all = merged.OrderByDescending(i => i.OccurredAtUtc).ToList();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = SearchInput.Text?.Trim() ?? string.Empty;
        IEnumerable<TimelineListItem> items = _filter switch
        {
            "Fuel" => _all.Where(i => i.Kind == TimelineItemKind.Fuel),
            "Service" => _all.Where(i => i.Kind == TimelineItemKind.Service),
            "Part" => _all.Where(i => i.Kind == TimelineItemKind.Part),
            "Upgrade" => _all.Where(i => i.Kind == TimelineItemKind.Upgrade),
            "Other" => _all.Where(i => i.Kind == TimelineItemKind.Other),
            _ => _all
        };

        if (!string.IsNullOrWhiteSpace(q))
        {
            items = items.Where(i =>
                i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        _shown.Clear();
        string lastMonth = string.Empty;
        foreach (var it in items)
        {
            var mKey = it.OccurredAtUtc.ToLocalTime().ToString("MMMM yyyy");
            var header = mKey != lastMonth ? mKey : string.Empty;
            lastMonth = mKey;
            _shown.Add(new TimelineListItem
            {
                Id = it.Id,
                Kind = it.Kind,
                MonthHeader = header,
                OccurredAtUtc = it.OccurredAtUtc,
                IconGlyph = it.IconGlyph,
                Title = it.Title,
                Subtitle = it.Subtitle,
                PrimaryValue = it.PrimaryValue,
                SecondaryValue = it.SecondaryValue,
                AccentColor = it.AccentColor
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

        foreach (var (btn, key) in new[] { (BtnAll, "All"), (BtnFuel, "Fuel"), (BtnService, "Service"), (BtnPart, "Part"), (BtnUpgrade, "Upgrade"), (BtnOther, "Other") })
        {
            var sel = _filter == key;
            btn.BackgroundColor = sel ? activeBg : idleBg;
            btn.TextColor = sel ? activeFg : idleFg;
            btn.BorderColor = sel ? activeBg : idleBorder;
            btn.BorderWidth = 1;
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => ApplyFilter();

    private void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string key)
        {
            _filter = key;
            UpdateFilterButtons();
            ApplyFilter();
        }
    }

    private async void OnFabClicked(object? sender, EventArgs e)
    {
        await Controls.MotionHelper.PulseFabAsync(FabBtn);
        await Controls.QuickAddSheet.OpenAsync();
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is TimelineListItem item)
        {
            FeedList.SelectedItem = null;
            var route = item.Kind == TimelineItemKind.Fuel ? nameof(FuelEntryEditorPage) : nameof(ExpenseEditorPage);
            await Shell.Current.GoToAsync($"{route}?id={Uri.EscapeDataString(item.Id)}");
        }
    }
}
