using CarPulse.App.Controls;
using CarPulse.App.Services;
using CarPulse.App.Views;
using CarPulse.Core.Services;

namespace CarPulse.App;

public partial class AppShell : Shell
{
    private readonly AppStateService _state;
    private static bool _routesRegistered;

    public AppShell(AppStateService state)
    {
        InitializeComponent();
        _state = state;

        if (!_routesRegistered)
        {
            _routesRegistered = true;
            Routing.RegisterRoute(nameof(FuelEntryEditorPage), typeof(FuelEntryEditorPage));
            Routing.RegisterRoute(nameof(ExpenseEditorPage), typeof(ExpenseEditorPage));
            Routing.RegisterRoute(nameof(VehicleEditorPage), typeof(VehicleEditorPage));
            Routing.RegisterRoute(nameof(RemindersPage), typeof(RemindersPage));
            Routing.RegisterRoute(nameof(CalculatorPage), typeof(CalculatorPage));
            Routing.RegisterRoute(nameof(StatsPage), typeof(StatsPage));
            Routing.RegisterRoute(nameof(VehiclesPage), typeof(VehiclesPage));
            Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
            Routing.RegisterRoute(nameof(TripLogPage), typeof(TripLogPage));
            Routing.RegisterRoute(nameof(ChartsPage), typeof(ChartsPage));
            Routing.RegisterRoute(nameof(MyStationsPage), typeof(MyStationsPage));
            Routing.RegisterRoute(nameof(DocumentVaultPage), typeof(DocumentVaultPage));
            Routing.RegisterRoute(nameof(VehicleSpecsPage), typeof(VehicleSpecsPage));
            Routing.RegisterRoute(nameof(TyreTrackerPage), typeof(TyreTrackerPage));
        }

        _state.DataChanged += RefreshHeader;
        RefreshHeader();
    }

    private void RefreshHeader() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        try
        {
            var v = await _state.EnsureActiveVehicleAsync();
            var odo = await _state.Database.GetLatestOdometerKmAsync(v);
            var dLabel = UnitConverter.DistanceLabel(_state.Settings.DistanceUnit);
            FlyoutSubtitle.Text = odo > 0
                ? $"{v.Name} · {UnitConverter.FromKm(odo, _state.Settings.DistanceUnit):N0} {dLabel}"
                : v.Name;
        }
        catch { }
    });

    private async void OnQuickAddClicked(object? sender, EventArgs e)
    {
        FlyoutIsPresented = false;
        await QuickAddSheet.OpenAsync();
    }

    // Direct FlyoutItem/Tab assignment avoids MAUI Shell relative/absolute URI crashes when switching tabs from another FlyoutItem.
    private void OnJumpFuelClicked(object? sender, EventArgs e)
    {
        FlyoutIsPresented = false;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            CurrentItem = MainTabsItem;
            MainTabsItem.CurrentItem = FuelTab;
        });
    }

    private void OnJumpServiceClicked(object? sender, EventArgs e)
    {
        FlyoutIsPresented = false;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            CurrentItem = MainTabsItem;
            MainTabsItem.CurrentItem = ServiceTab;
        });
    }

    private async void OnAddCostClicked(object? sender, EventArgs e)
    {
        FlyoutIsPresented = false;
        await GoToAsync(nameof(ExpenseEditorPage));
    }

    private async void OnCostStatsClicked(object? sender, EventArgs e)
    {
        FlyoutIsPresented = false;
        await GoToAsync($"{nameof(StatsPage)}?tab=1");
    }

    public bool HandleBackToHome()
    {
        if (FlyoutIsPresented)
        {
            FlyoutIsPresented = false;
            return true;
        }

        if ((Navigation?.ModalStack.Count ?? 0) > 0)
            return false;

        if ((Navigation?.NavigationStack.Count ?? 1) > 1)
            return false;

        if (CurrentItem != MainTabsItem || MainTabsItem.CurrentItem != HomeTab)
        {
            CurrentItem = MainTabsItem;
            MainTabsItem.CurrentItem = HomeTab;
            return true;
        }

        return false;
    }

    protected override bool OnBackButtonPressed()
    {
        if (HandleBackToHome())
            return true;
        return base.OnBackButtonPressed();
    }
}
