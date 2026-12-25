using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV31Tests
{
    private static readonly DateTime BaseTime = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NumberParser_DistinguishesThousandsCommasFromEuropeanDecimals()
    {
        Assert.Equal(1234, NumberParser.ParseFlexibleDouble("1,234"));
        Assert.Equal(42560, NumberParser.ParseFlexibleDouble("42,560"));
        Assert.Equal(123456, NumberParser.ParseFlexibleDouble("1,23,456"));
        Assert.Equal(1234.56, NumberParser.ParseFlexibleDouble("1,234.56"));
        Assert.Equal(1234.56, NumberParser.ParseFlexibleDouble("1.234,56"));
        Assert.Equal(12.5, NumberParser.ParseFlexibleDouble("12,5"));
        Assert.Equal(0.5, NumberParser.ParseFlexibleDouble("0,5"));
        Assert.Equal(98.37, NumberParser.ParseFlexibleDouble("98,37"));
        Assert.Null(NumberParser.ParseFlexibleDouble("  "));
    }

    [Fact]
    public void CsvImport_HonorsHeaderUnits_MultilineNotes_ThousandsComma_AndRegularService()
    {
        var settings = new AppSettings { DistanceUnit = DistanceUnit.Kilometers, VolumeUnit = VolumeUnit.Liters };
        var csv = """
            ## Log
            Date,Odometer(mi),Volume(gal),TotalCost,FullTank,Notes
            2026-06-01 10:00,"1,000",10,45.50,1,"First line
            Second line note"
            ## Costs
            Date,Category,Title,TotalCost
            2026-06-02,Maintenance,"Regular service","1,500"
            """;

        var result = CsvImportService.ImportCsv(csv, "v1", settings);

        Assert.Single(result.FuelEntries);
        Assert.Equal(1000 * UnitConverter.KmPerMile, result.FuelEntries[0].OdometerKm, 2);
        Assert.Equal(10 * UnitConverter.LitersPerUsGallon, result.FuelEntries[0].VolumeLiters, 2);
        Assert.Contains("Second line note", result.FuelEntries[0].Notes);

        Assert.Single(result.ExpenseEntries);
        Assert.Equal(1500, result.ExpenseEntries[0].TotalCost, 2);
        Assert.Equal(ExpenseGroup.Service, result.ExpenseEntries[0].Group);
    }

    [Fact]
    public void BackupDeserialize_HandlesExplicitNullCollections()
    {
        var json = "{\"schemaVersion\":3,\"settings\":null,\"vehicles\":null,\"fuelEntries\":null,\"documents\":null}";
        var b = BackupService.Deserialize(json);
        Assert.NotNull(b.Settings);
        Assert.Empty(b.Vehicles);
        Assert.Empty(b.FuelEntries);
        Assert.Empty(b.Documents);
    }

    [Fact]
    public void Dashboard_PeriodDoesNotMixAllTimePartialFallback_AndUsesSameTankPriceDelta()
    {
        var now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var entries = new List<FuelEntry>
        {
            new() { Id = "p1", TankNumber = 1, OccurredAtUtc = now.AddMonths(-5), OdometerKm = 1000, VolumeLiters = 20, PricePerLiter = 100, TotalCost = 2000, IsFullTank = false },
            new() { Id = "p2", TankNumber = 1, OccurredAtUtc = now.AddMonths(-4), OdometerKm = 1300, VolumeLiters = 20, PricePerLiter = 102, TotalCost = 2040, IsFullTank = false },
            // Tank 2 CNG fill in between should not contaminate Tank 1 price delta
            new() { Id = "c1", TankNumber = 2, OccurredAtUtc = now.AddDays(-10), OdometerKm = 1500, VolumeLiters = 8, PricePerLiter = 80, TotalCost = 640, IsFullTank = false },
            // Only 1 Tank 1 fill in ThisMonth
            new() { Id = "p3", TankNumber = 1, OccurredAtUtc = now.AddDays(-2), OdometerKm = 1650, VolumeLiters = 10, PricePerLiter = 105, TotalCost = 1050, IsFullTank = false }
        };
        var trips = new List<TripEntry>
        {
            new() { Id = "t1", VehicleId = "v1", EndOdometerKm = 1720, DistanceKm = 70 }
        };

        var sMonth = DashboardAggregator.Build(null, entries, [], DashboardPeriod.ThisMonth, now, trips);
        // Only 1 fill in ThisMonth => no all-time partial fallback leaked in
        Assert.Null(sMonth.WeightedAvgKmPerLiter);
        // Same-tank (Tank 1) delta: 105 - 102 = +3 (NOT 105 - 80 = +25)
        Assert.Equal(3.0, sMonth.LastPriceDeltaPerLiter!.Value, 3);
        // Latest odometer includes TripEntry.EndOdometerKm
        Assert.Equal(1720, sMonth.LatestOdometerKm!.Value, 1);
    }

    [Fact]
    public void UnitConverter_And_HtmlReport_And_Templates_HonorSettings()
    {
        Assert.Equal("18.500 km/L", UnitConverter.FormatEfficiency(18.5, EfficiencyUnit.KmPerLiter, showThreeDecimals: true));

        var vehicle = new Vehicle { Id = "v1", Name = "Sedan" };
        var settings = new AppSettings { ReminderDueSoonDays = 3, ReminderDueSoonKm = 100 };
        var reminders = new List<Reminder>
        {
            new() { Id = "r1", VehicleId = "v1", Title = "Service Soon", NextDueDateUtc = DateTime.UtcNow.AddDays(10), IsEnabled = true }
        };
        var html = HtmlReportService.GenerateVehicleReport(vehicle, [], [], reminders, settings, DateTime.UtcNow);
        // 10 days > custom threshold 3 days => status should be "ok", not "soon"
        Assert.Contains("class=\"ok\"", html);

        var tpl = ServiceTemplates.Defaults.First(t => t.Key == "oil");
        Assert.Contains("mi", tpl.FormatSummary(DistanceUnit.Miles));
    }

    [Fact]
    public void BiFuel_CsvRoundTripPreservesTankNumber_AndDashboardDoesNotMixTanks()
    {
        var settings = new AppSettings();
        var vehicle = new Vehicle
        {
            Id = "v1", Name = "BiFuel Car", IsBiFuel = true,
            PrimaryFuelType = FuelType.Petrol, SecondaryFuelType = FuelType.Cng
        };
        var entries = new List<FuelEntry>
        {
            new() { Id = "p1", VehicleId = "v1", TankNumber = 1, OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 20, PricePerLiter = 100, TotalCost = 2000, IsFullTank = true },
            new() { Id = "c1", VehicleId = "v1", TankNumber = 2, OccurredAtUtc = BaseTime.AddDays(1), OdometerKm = 1100, VolumeLiters = 10, PricePerLiter = 80, TotalCost = 800, IsFullTank = true },
            new() { Id = "p2", VehicleId = "v1", TankNumber = 1, OccurredAtUtc = BaseTime.AddDays(4), OdometerKm = 1300, VolumeLiters = 20, PricePerLiter = 100, TotalCost = 2000, IsFullTank = true },
            new() { Id = "c2", VehicleId = "v1", TankNumber = 2, OccurredAtUtc = BaseTime.AddDays(6), OdometerKm = 1350, VolumeLiters = 10, PricePerLiter = 85, TotalCost = 850, IsFullTank = true }
        };

        var csv = CsvExportService.ExportFuelCsv(entries, settings);
        var imported = CsvImportService.ImportCsv(csv, "v1", settings);
        Assert.Equal(2, imported.FuelEntries.Count(e => e.TankNumber == 1));
        Assert.Equal(2, imported.FuelEntries.Count(e => e.TankNumber == 2));

        var combined = DashboardAggregator.Build(vehicle, entries, [], DashboardPeriod.AllTime, BaseTime.AddDays(10));
        Assert.Equal(15.0, combined.WeightedAvgKmPerLiter!.Value, 4);
        Assert.Equal(5650.0, combined.TotalFuelCost, 2);

        var tank2Only = DashboardAggregator.Build(vehicle, entries.Where(e => e.TankNumber == 2), [], DashboardPeriod.AllTime, BaseTime.AddDays(10));
        Assert.Equal(25.0, tank2Only.WeightedAvgKmPerLiter!.Value, 4);
    }

    [Fact]
    public void Dashboard_CostPerKmConsistent_AndIncludesTripOdometersInPeriod()
    {
        var now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var fuel = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = now.AddDays(-20), OdometerKm = 1000, VolumeLiters = 20, PricePerLiter = 100, TotalCost = 2000, IsFullTank = true },
            new() { Id = "2", OccurredAtUtc = now.AddDays(-10), OdometerKm = 1400, VolumeLiters = 20, PricePerLiter = 100, TotalCost = 2000, IsFullTank = true },
            new() { Id = "3", OccurredAtUtc = now.AddDays(-5), OdometerKm = 1450, VolumeLiters = 30, PricePerLiter = 100, TotalCost = 3000, IsFullTank = false }
        };
        var trips = new List<TripEntry>
        {
            new() { Id = "t1", StartedAtUtc = now.AddDays(-2), EndOdometerKm = 1500, DistanceKm = 50 }
        };

        var summary = DashboardAggregator.Build(null, fuel, [], DashboardPeriod.ThisMonth, now, trips);
        Assert.Equal(500.0, summary.DistanceDrivenKm, 1);
        Assert.Equal(summary.FuelCostPerKm!.Value, summary.TotalCostPerKm!.Value, 4);
    }

    [Fact]
    public void PreviewEntry_WarnsSameTimestampLowerOdometer_AndCsvRejectsNegatives()
    {
        var existing = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 5000, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true }
        };
        var candidate = new FuelEntry
        {
            Id = "2", OccurredAtUtc = BaseTime, OdometerKm = 4900, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true
        };
        var preview = FuelEfficiencyCalculator.PreviewEntry(existing, candidate);
        Assert.Contains(preview.Warnings, w => w.Contains("same time", StringComparison.OrdinalIgnoreCase));

        var csv = """
            ## Log
            Date,Odometer(km),Volume(L),PricePerUnit,TotalCost,FullTank
            2026-06-01,1000,20,-100,2000,1
            2026-06-02,1200,20,100,-2000,1
            ## Costs
            Date,Category,Title,PartsCost,LaborCost,TotalCost
            2026-06-03,Service,Oil,-500,600,100
            """;
        var res = CsvImportService.ImportCsv(csv, "v1", new AppSettings());
        Assert.Empty(res.FuelEntries);
        Assert.Empty(res.ExpenseEntries);
        Assert.Equal(3, res.SkippedInvalidRows);
    }

    [Fact]
    public void HtmlReport_EscapesCurrencySymbolInSummaryCards()
    {
        var vehicle = new Vehicle { Id = "v1", Name = "Car" };
        var settings = new AppSettings { CurrencySymbol = "<$>" };
        var html = HtmlReportService.GenerateVehicleReport(vehicle, [], [], [], settings, BaseTime);
        Assert.DoesNotContain("<$>", html);
        Assert.Contains("&lt;$&gt;", html);
    }

    [Fact]
    public void ForwardEfficiency_UsesNextNewerOdoOverCurrentLiters_AndLeavesLatestEmpty()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "a", TankNumber = 1, OccurredAtUtc = BaseTime, OdometerKm = 10000, VolumeLiters = 40 },
            new() { Id = "b", TankNumber = 1, OccurredAtUtc = BaseTime.AddDays(10), OdometerKm = 10600, VolumeLiters = 30 },
            new() { Id = "c", TankNumber = 1, OccurredAtUtc = BaseTime.AddDays(20), OdometerKm = 11050, VolumeLiters = 25 },
            new() { Id = "t2_a", TankNumber = 2, OccurredAtUtc = BaseTime.AddDays(5), OdometerKm = 10200, VolumeLiters = 10 },
            new() { Id = "t2_b", TankNumber = 2, OccurredAtUtc = BaseTime.AddDays(12), OdometerKm = 10450, VolumeLiters = 8 }
        };

        var fwd = FuelEfficiencyCalculator.ComputeForwardEfficiencyByEntryId(entries);
        // Tank 1: A = (10600 - 10000) / 40 = 15, B = (11050 - 10600) / 30 = 15, C = latest (null)
        Assert.Equal(15.0, fwd["a"].KmPerLiter!.Value, 4);
        Assert.Equal(600.0, fwd["a"].DistanceKm!.Value, 2);
        Assert.Equal(15.0, fwd["b"].KmPerLiter!.Value, 4);
        Assert.Equal(450.0, fwd["b"].DistanceKm!.Value, 2);
        Assert.True(fwd["c"].IsLatest);
        Assert.Null(fwd["c"].KmPerLiter);

        // Tank 2 computed independently: (10450 - 10200) / 10 = 25, t2_b = latest
        Assert.Equal(25.0, fwd["t2_a"].KmPerLiter!.Value, 4);
        Assert.True(fwd["t2_b"].IsLatest);

        // Missed fill before next flags chain break without bogus FE
        entries.Add(new FuelEntry { Id = "d", TankNumber = 1, OccurredAtUtc = BaseTime.AddDays(30), OdometerKm = 12000, VolumeLiters = 20, IsMissedFill = true });
        var fwdMissed = FuelEfficiencyCalculator.ComputeForwardEfficiencyByEntryId(entries);
        Assert.True(fwdMissed["c"].IsChainBreakBeforeNext);
        Assert.Null(fwdMissed["c"].KmPerLiter);
        Assert.True(fwdMissed["d"].IsLatest);
    }
}
