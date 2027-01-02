using CarPulse.App.Services;
using CarPulse.Core.Models;

namespace CarPulse.App.Views;

public partial class GeneralSettingsPage : ContentPage
{
    private static readonly (string Symbol, string Label)[] CurrencyOptions =
    [
        ("₹", "₹ INR"),
        ("$", "$ USD"),
        ("€", "€ EUR"),
        ("£", "£ GBP"),
        ("¥", "¥ JPY / CNY"),
        ("A$", "A$ AUD"),
        ("C$", "C$ CAD"),
        ("CHF", "CHF"),
        ("AED", "AED"),
        ("SAR", "SAR"),
        ("S$", "S$ SGD"),
        ("NZ$", "NZ$ NZD"),
        ("₩", "₩ KRW"),
        ("R$", "R$ BRL"),
        ("R", "R ZAR"),
        ("₺", "₺ TRY"),
        ("₱", "₱ PHP"),
        ("฿", "฿ THB"),
        ("Rp", "Rp IDR"),
        ("RM", "RM MYR"),
        ("₫", "₫ VND"),
        ("kr", "kr SEK / NOK"),
        ("zł", "zł PLN"),
        ("₽", "₽ RUB"),
        ("MX$", "MX$ MXN")
    ];

    private readonly AppStateService _state;
    private bool _loading;

    public GeneralSettingsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
        CurrencyPicker.ItemsSource = CurrencyOptions.Select(c => c.Label).ToList();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        LoadPrefs();
    }

    private void LoadPrefs()
    {
        _loading = true;
        try
        {
            var s = _state.Settings;
            OwnerEntry.Text = s.OwnerName;
            var curIdx = Array.FindIndex(CurrencyOptions, c => string.Equals(c.Symbol, s.CurrencySymbol, StringComparison.OrdinalIgnoreCase));
            CurrencyPicker.SelectedIndex = curIdx >= 0 ? curIdx : 0;
            DistPicker.SelectedIndex = (int)s.DistanceUnit;
            VolPicker.SelectedIndex = (int)s.VolumeUnit;
            EffPicker.SelectedIndex = (int)s.EfficiencyUnit;
            ThemePicker.SelectedIndex = (int)s.ThemeMode;
            DateFmtPicker.SelectedItem = s.DateFormat;
            if (DateFmtPicker.SelectedIndex < 0) DateFmtPicker.SelectedIndex = 0;
            ThreeDecSwitch.IsToggled = s.ShowThreeDecimals;
            DefaultFullSwitch.IsToggled = s.DefaultFullTank;
            DefaultTripSwitch.IsToggled = s.DefaultTripCounterMode;
        }
        finally
        {
            _loading = false;
        }
    }

    private void Persist()
    {
        if (_loading) return;
        var s = _state.Settings;
        s.OwnerName = OwnerEntry.Text?.Trim() ?? string.Empty;
        s.CurrencySymbol = CurrencyPicker.SelectedIndex >= 0 && CurrencyPicker.SelectedIndex < CurrencyOptions.Length
            ? CurrencyOptions[CurrencyPicker.SelectedIndex].Symbol
            : "₹";
        if (DistPicker.SelectedIndex >= 0) s.DistanceUnit = (DistanceUnit)DistPicker.SelectedIndex;
        if (VolPicker.SelectedIndex >= 0) s.VolumeUnit = (VolumeUnit)VolPicker.SelectedIndex;
        if (EffPicker.SelectedIndex >= 0) s.EfficiencyUnit = (EfficiencyUnit)EffPicker.SelectedIndex;
        if (ThemePicker.SelectedIndex >= 0) s.ThemeMode = (AppThemeMode)ThemePicker.SelectedIndex;
        if (DateFmtPicker.SelectedItem is string df && !string.IsNullOrWhiteSpace(df)) s.DateFormat = df;
        s.ShowThreeDecimals = ThreeDecSwitch.IsToggled;
        s.DefaultFullTank = DefaultFullSwitch.IsToggled;
        s.DefaultTripCounterMode = DefaultTripSwitch.IsToggled;
        _state.SaveSettings(s, scheduleNotifications: false, triggerSync: true, triggerAutoBackup: false);
    }

    private void OnSettingEntryUnfocused(object? sender, FocusEventArgs e) => Persist();
    private void OnPreferenceChanged(object? sender, EventArgs e) => Persist();
    private void OnPreferenceToggled(object? sender, ToggledEventArgs e) => Persist();
}
