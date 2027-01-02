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
            Routing.RegisterRoute(nameof(PlannerPage), typeof(PlannerPage));
            Routing.RegisterRoute(nameof(ChecklistsPage), typeof(ChecklistsPage));
            Routing.RegisterRoute(nameof(CalculatorPage), typeof(CalculatorPage));
            Routing.RegisterRoute(nameof(StatsPage), typeof(StatsPage));
            Routing.RegisterRoute(nameof(VehiclesPage), typeof(VehiclesPage));
            Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
            Routing.RegisterRoute(nameof(GeneralSettingsPage), typeof(GeneralSettingsPage));
            Routing.RegisterRoute(nameof(AlertsSecuritySettingsPage), typeof(AlertsSecuritySettingsPage));
            Routing.RegisterRoute(nameof(ExportsReportsSettingsPage), typeof(ExportsReportsSettingsPage));
            Routing.RegisterRoute(nameof(ChangelogPage), typeof(ChangelogPage));
            Routing.RegisterRoute(nameof(BackupRestorePage), typeof(BackupRestorePage));
            Routing.RegisterRoute(nameof(ChartsPage), typeof(ChartsPage));
            Routing.RegisterRoute(nameof(DocumentVaultPage), typeof(DocumentVaultPage));
            Routing.RegisterRoute(nameof(VehicleSpecsPage), typeof(VehicleSpecsPage));
            Routing.RegisterRoute(nameof(TyreTrackerPage), typeof(TyreTrackerPage));
            Routing.RegisterRoute(nameof(ServiceLogPage), typeof(ServiceLogPage));
            Routing.RegisterRoute(nameof(TripsPage), typeof(TripsPage));
            Routing.RegisterRoute(nameof(TripDetailPage), typeof(TripDetailPage));
            Routing.RegisterRoute(nameof(TripInsightsPage), typeof(TripInsightsPage));
            Routing.RegisterRoute(nameof(TripSettingsPage), typeof(TripSettingsPage));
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

    public void NavigateToTrips() => MainThread.BeginInvokeOnMainThread(() =>
    {
        CurrentItem = MainTabsItem;
        MainTabsItem.CurrentItem = TripsTab;
    });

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
