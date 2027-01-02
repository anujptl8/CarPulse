using CarPulse.App.Data;
using CarPulse.App.Services;
using CarPulse.App.Views;
using Microsoft.Extensions.Logging;

namespace CarPulse.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        // Core offline services
        builder.Services.AddSingleton<CarPulseDatabase>();
        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddSingleton<AttachmentStore>();
        builder.Services.AddSingleton<AppStateService>();
        builder.Services.AddSingleton<AppUpdateCoordinator>();
        builder.Services.AddSingleton<CarCatalogClient>();
        builder.Services.AddSingleton<TripRecorderManager>();

        // Pages (Shell resolves via DI)
        builder.Services.AddTransient<DashboardPage>();
        builder.Services.AddTransient<FuelLogPage>();
        builder.Services.AddTransient<FuelEntryEditorPage>();
        builder.Services.AddTransient<ServiceLogPage>();
        builder.Services.AddTransient<ExpenseEditorPage>();
        builder.Services.AddTransient<TimelinePage>();
        builder.Services.AddTransient<VehiclesPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<GeneralSettingsPage>();
        builder.Services.AddTransient<AlertsSecuritySettingsPage>();
        builder.Services.AddTransient<ExportsReportsSettingsPage>();
        builder.Services.AddTransient<ChangelogPage>();
        builder.Services.AddTransient<BackupRestorePage>();
        builder.Services.AddTransient<VehicleEditorPage>();
        builder.Services.AddTransient<RemindersPage>();
        builder.Services.AddTransient<PlannerPage>();
        builder.Services.AddTransient<ChecklistsPage>();
        builder.Services.AddTransient<CalculatorPage>();
        builder.Services.AddTransient<StatsPage>();
        builder.Services.AddTransient<ChartsPage>();
        builder.Services.AddTransient<DocumentVaultPage>();
        builder.Services.AddTransient<VehicleSpecsPage>();
        builder.Services.AddTransient<TyreTrackerPage>();
        builder.Services.AddTransient<TripsPage>();
        builder.Services.AddTransient<TripDetailPage>();
        builder.Services.AddTransient<TripInsightsPage>();
        builder.Services.AddTransient<TripSettingsPage>();

        return builder.Build();
    }
}
