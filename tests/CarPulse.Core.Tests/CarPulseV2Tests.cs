using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV2Tests
{
    private static readonly DateTime BaseTime = new(2026, 2, 1, 9, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void CsvImport_RoundTripsCarPulseFuelExportAndSkipsDuplicates()
    {
        var settings = new AppSettings { CurrencySymbol = "₹", DistanceUnit = DistanceUnit.Kilometers, VolumeUnit = VolumeUnit.Liters };
        var original = new List<FuelEntry>
        {
            new() { Id = "1", VehicleId = "v1", OccurredAtUtc = BaseTime, OdometerKm = 10000, VolumeLiters = 30, PricePerLiter = 100, TotalCost = 3000, IsFullTank = true, StationName = "Shell, Main" },
            new() { Id = "2", VehicleId = "v1", OccurredAtUtc = BaseTime.AddDays(7), OdometerKm = 10480, VolumeLiters = 32, PricePerLiter = 102.5, TotalCost = 3280, IsFullTank = true, Notes = "Highway \"trip\"" }
        };
        FuelEfficiencyCalculator.Recalculate(original);
        var csv = CsvExportService.ExportFuelCsv(original, settings);

        var first = CsvImportService.ImportCsv(csv, "v1", settings);
        Assert.Equal(2, first.FuelEntries.Count);
        Assert.Equal(0, first.SkippedDuplicates);
        Assert.Equal("Shell, Main", first.FuelEntries[0].StationName);
        Assert.Equal("Highway \"trip\"", first.FuelEntries[1].Notes);

        var second = CsvImportService.ImportCsv(csv, "v1", settings, existingFuel: first.FuelEntries);
        Assert.Empty(second.FuelEntries);
        Assert.Equal(2, second.SkippedDuplicates);
    }

    [Fact]
    public void CsvImport_ParsesMultiSectionSemicolonCsv()
    {
        var csv = """
## Vehicle
Name;Make;Model
MyCar;Honda;Civic
## Log
Data;Odo;Fuel;Full;Price;VolumePrice;Missed;City;Highway;Notes
2026-02-01;20000;35.5;1;3550;100;0;60;40;Morning fill
2026-02-10;20500;30.0;1;3060;102;0;0;100;Road trip
2026-02-15;20900;25.0;0;2550;;1;50;50;Forgot previous
## Costs
CostTitle;Data;Odo;Price;Notes
Oil Change;2026-02-12;20600;4500;Synthetic 5W-30
""";
        var settings = new AppSettings();
        var res = CsvImportService.ImportCsv(csv, "v1", settings);

        Assert.Equal("Multi-section CSV", res.DetectedFormat);
        Assert.Equal(3, res.FuelEntries.Count);
        Assert.Equal(20000, res.FuelEntries[0].OdometerKm);
        Assert.Equal(3550, res.FuelEntries[0].TotalCost);
        Assert.Equal(100, res.FuelEntries[0].PricePerLiter);
        Assert.True(res.FuelEntries[2].IsMissedFill);
        Assert.Equal(102, res.FuelEntries[2].PricePerLiter, 2);
        Assert.Single(res.ExpenseEntries);
        Assert.Equal("Oil Change", res.ExpenseEntries[0].Title);
        Assert.Equal(4500, res.ExpenseEntries[0].TotalCost);
    }

    [Fact]
    public void Recalculate_BiFuelTanksComputeIndependently()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "p1", TankNumber = 1, OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true },
            new() { Id = "c1", TankNumber = 2, OccurredAtUtc = BaseTime.AddDays(1), OdometerKm = 1100, VolumeLiters = 10, TotalCost = 800, IsFullTank = true },
            new() { Id = "p2", TankNumber = 1, OccurredAtUtc = BaseTime.AddDays(4), OdometerKm = 1300, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true },
            new() { Id = "c2", TankNumber = 2, OccurredAtUtc = BaseTime.AddDays(6), OdometerKm = 1350, VolumeLiters = 10, TotalCost = 850, IsFullTank = true }
        };

        var byId = FuelEfficiencyCalculator.Recalculate(entries).ToDictionary(e => e.Id);
        // Tank 1: 1300 - 1000 = 300 / 20 = 15 km/L
        Assert.Equal(15.0, byId["p2"].ComputedKmPerLiter!.Value, 4);
        // Tank 2: 1350 - 1100 = 250 / 10 = 25 km/kg
        Assert.Equal(25.0, byId["c2"].ComputedKmPerLiter!.Value, 4);
    }

    [Fact]
    public void HtmlReport_EscapesHtmlAndIncludesBiFuelSection()
    {
        var vehicle = new Vehicle
        {
            Id = "v1", Name = "X300 <Test>", Make = "Honda", Model = "City",
            IsBiFuel = true, PrimaryFuelType = FuelType.Petrol, SecondaryFuelType = FuelType.Cng
        };
        var fuel = new List<FuelEntry>
        {
            new() { Id = "f1", VehicleId = "v1", TankNumber = 1, OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true, Notes = "<script>alert(1)</script>" }
        };
        var exp = new List<ExpenseEntry>
        {
            new() { Id = "e1", VehicleId = "v1", Group = ExpenseGroup.Part, CategoryName = "Battery", Title = "Amaron", TotalCost = 5200, OccurredAtUtc = BaseTime }
        };
        var rems = new List<Reminder>
        {
            new() { Id = "r1", VehicleId = "v1", Title = "Oil Change", NextDueOdometerKm = 1500, IsEnabled = true }
        };

        var html = HtmlReportService.GenerateVehicleReport(vehicle, fuel, exp, rems, new AppSettings(), BaseTime.AddDays(1));
        Assert.Contains("Bi-Fuel Tank Summary", html);
        Assert.Contains("X300 &lt;Test&gt;", html);
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("Amaron", html);
        Assert.Contains("Oil Change", html);
    }
}
