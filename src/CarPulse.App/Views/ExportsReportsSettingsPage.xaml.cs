using System.Text;
using CarPulse.App.Services;
using CarPulse.Core.Services;

namespace CarPulse.App.Views;

public partial class ExportsReportsSettingsPage : ContentPage
{
    private readonly AppStateService _state;

    public ExportsReportsSettingsPage(AppStateService state)
    {
        InitializeComponent();
        _state = state;
    }

    private async void OnExportFuelCsvClicked(object? sender, EventArgs e)
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var entries = FuelEfficiencyCalculator.Recalculate(await _state.Database.GetFuelEntriesAsync(vehicle.Id));
        await SettingsPage.ShareTextFileAsync($"carpulse_fuel_{DateTime.Now:yyyyMMdd}.csv", CsvExportService.ExportFuelCsv(entries, _state.Settings), "Fuel Log CSV");
    }

    private async void OnExportExpenseCsvClicked(object? sender, EventArgs e)
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var entries = await _state.Database.GetExpensesAsync(vehicle.Id);
        await SettingsPage.ShareTextFileAsync($"carpulse_service_{DateTime.Now:yyyyMMdd}.csv", CsvExportService.ExportExpensesCsv(entries, _state.Settings), "Service & Parts CSV");
    }

    private async void OnImportCsvClicked(object? sender, EventArgs e)
    {
        try
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select Car Pulse or compatible CSV file" });
            if (picked == null) return;

            await using var stream = await picked.OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var csv = await reader.ReadToEndAsync();

            var vehicle = await _state.EnsureActiveVehicleAsync();
            var result = CsvImportService.ImportCsv(
                csv, vehicle.Id, _state.Settings,
                await _state.Database.GetFuelEntriesAsync(vehicle.Id),
                await _state.Database.GetExpensesAsync(vehicle.Id));

            await _state.Database.SaveFuelEntriesBulkAsync(result.FuelEntries, vehicle.Id);
            await _state.Database.SaveExpensesBulkAsync(result.ExpenseEntries);

            _state.NotifyDataChanged();
            await DisplayAlertAsync(
                "CSV Import Complete",
                $"Format: {result.DetectedFormat}\nAdded: {result.FuelEntries.Count} fuel, {result.ExpenseEntries.Count} service/cost\nSkipped: {result.SkippedDuplicates} duplicates, {result.SkippedInvalidRows} invalid rows",
                "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Import Failed", ex.Message, "OK");
        }
    }

    private async void OnExportReportClicked(object? sender, EventArgs e)
    {
        var vehicle = await _state.EnsureActiveVehicleAsync();
        var html = HtmlReportService.GenerateVehicleReport(
            vehicle,
            await _state.Database.GetFuelEntriesAsync(vehicle.Id),
            await _state.Database.GetExpensesAsync(vehicle.Id),
            await _state.Database.GetRemindersAsync(vehicle.Id),
            _state.Settings,
            DateTime.UtcNow);
        await SettingsPage.ShareTextFileAsync($"carpulse_report_{DateTime.Now:yyyyMMdd}.html", html, "Car Pulse Report (Print to PDF)");
    }
}
