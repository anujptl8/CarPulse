using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseCoreTests
{
    private static readonly DateTime BaseTime = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Recalculate_BasicFullTankSequence_ComputesExactEfficiencyAndWeightedAverage()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 10000, VolumeLiters = 40, TotalCost = 4000, PricePerLiter = 100, IsFullTank = true },
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(10), OdometerKm = 10600, VolumeLiters = 40, TotalCost = 4200, PricePerLiter = 105, IsFullTank = true },
            new() { Id = "3", OccurredAtUtc = BaseTime.AddDays(20), OdometerKm = 10900, VolumeLiters = 15, TotalCost = 1500, PricePerLiter = 100, IsFullTank = true }
        };

        var result = FuelEfficiencyCalculator.Recalculate(entries);
        var byId = result.ToDictionary(e => e.Id);

        Assert.Null(byId["1"].ComputedKmPerLiter);
        Assert.Equal(15.0, byId["2"].ComputedKmPerLiter!.Value, 4);
        Assert.Equal(7.0, byId["2"].ComputedCostPerKm!.Value, 4);
        Assert.Equal(20.0, byId["3"].ComputedKmPerLiter!.Value, 4);
        Assert.Equal(5.0, byId["3"].ComputedCostPerKm!.Value, 4);

        var summary = DashboardAggregator.Build(null, result, [], DashboardPeriod.AllTime, BaseTime.AddDays(25));
        // Weighted average = (600 + 300) / (40 + 15) = 900 / 55 = 16.3636..., NOT naive (15+20)/2 = 17.5
        Assert.Equal(900.0 / 55.0, summary.WeightedAvgKmPerLiter!.Value, 4);
        Assert.Equal(20.0, summary.LatestKmPerLiter!.Value, 4);
        Assert.Equal(20.0, summary.BestKmPerLiter!.Value, 4);
        Assert.Equal(15.0, summary.WorstKmPerLiter!.Value, 4);
    }

    [Fact]
    public void Recalculate_PartialFillsRollIntoNextFullTank()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true },
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(5), OdometerKm = 1200, VolumeLiters = 10, TotalCost = 1000, IsFullTank = false },
            new() { Id = "3", OccurredAtUtc = BaseTime.AddDays(9), OdometerKm = 1450, VolumeLiters = 12, TotalCost = 1200, IsFullTank = false },
            new() { Id = "4", OccurredAtUtc = BaseTime.AddDays(14), OdometerKm = 1800, VolumeLiters = 28, TotalCost = 2800, IsFullTank = true }
        };

        var byId = FuelEfficiencyCalculator.Recalculate(entries).ToDictionary(e => e.Id);

        Assert.True(byId["2"].IsEfficiencyPending);
        Assert.Null(byId["2"].ComputedKmPerLiter);
        Assert.Equal(200, byId["2"].ComputedDistanceKm);

        Assert.True(byId["3"].IsEfficiencyPending);
        Assert.Null(byId["3"].ComputedKmPerLiter);
        Assert.Equal(250, byId["3"].ComputedDistanceKm);

        // Total span = 1800 - 1000 = 800 km, total fuel = 10 + 12 + 28 = 50 L => 16 km/L
        Assert.Equal(800, byId["4"].ComputedSpanDistanceKm);
        Assert.Equal(50, byId["4"].ComputedSpanVolumeLiters);
        Assert.Equal(16.0, byId["4"].ComputedKmPerLiter!.Value, 4);
        Assert.Equal(5000 / 800.0, byId["4"].ComputedCostPerKm!.Value, 4);
    }

    [Fact]
    public void Recalculate_MissedFillResetsChainWithoutBogusEfficiency()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true },
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(5), OdometerKm = 1150, VolumeLiters = 10, TotalCost = 1000, IsFullTank = false },
            new() { Id = "3", OccurredAtUtc = BaseTime.AddDays(20), OdometerKm = 2500, VolumeLiters = 35, TotalCost = 3500, IsFullTank = true, IsMissedFill = true },
            new() { Id = "4", OccurredAtUtc = BaseTime.AddDays(27), OdometerKm = 2950, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true }
        };

        var byId = FuelEfficiencyCalculator.Recalculate(entries).ToDictionary(e => e.Id);

        Assert.True(byId["3"].IsChainBreak);
        Assert.Null(byId["3"].ComputedKmPerLiter);
        Assert.Equal(450, byId["4"].ComputedSpanDistanceKm);
        Assert.Equal(15.0, byId["4"].ComputedKmPerLiter!.Value, 4);
    }

    [Fact]
    public void Recalculate_BackdatedEntryRecomputesNeighbors()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true },
            new() { Id = "3", OccurredAtUtc = BaseTime.AddDays(10), OdometerKm = 1600, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true },
            // Inserted later with an earlier timestamp
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(5), OdometerKm = 1320, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true }
        };

        var byId = FuelEfficiencyCalculator.Recalculate(entries).ToDictionary(e => e.Id);

        Assert.Equal(320.0 / 20.0, byId["2"].ComputedKmPerLiter!.Value, 4);
        Assert.Equal(280.0 / 30.0, byId["3"].ComputedKmPerLiter!.Value, 4);
    }

    [Fact]
    public void TwoOfThreeCalculator_ComputesMissingValue()
    {
        var c1 = FuelEfficiencyCalculator.CalculateTwoOfThree(40, 102.5, null, "price");
        Assert.Equal(4100, c1.TotalCost);

        var c2 = FuelEfficiencyCalculator.CalculateTwoOfThree(null, 100, 3550, "total");
        Assert.Equal(35.5, c2.Volume);

        var c3 = FuelEfficiencyCalculator.CalculateTwoOfThree(25, null, 2600, "total");
        Assert.Equal(104, c3.UnitPrice);
    }

    [Fact]
    public void UnitConverter_EfficiencyConversionsAreAccurate()
    {
        Assert.Equal(10.0, UnitConverter.ConvertEfficiencyFromKmPerLiter(10.0, EfficiencyUnit.LitersPer100Km)!.Value, 4);
        Assert.Equal(23.521458, UnitConverter.ConvertEfficiencyFromKmPerLiter(10.0, EfficiencyUnit.MpgUs)!.Value, 3);
        Assert.Equal(28.248094, UnitConverter.ConvertEfficiencyFromKmPerLiter(10.0, EfficiencyUnit.MpgUk)!.Value, 3);
    }

    [Fact]
    public void PreviewEntry_WarnsOnBackwardOdometerAndOverCapacity()
    {
        var existing = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 5000, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true }
        };
        var candidate = new FuelEntry
        {
            Id = "2",
            OccurredAtUtc = BaseTime.AddDays(3),
            OdometerKm = 4900,
            VolumeLiters = 60,
            TotalCost = 6000,
            IsFullTank = true
        };

        var preview = FuelEfficiencyCalculator.PreviewEntry(existing, candidate, tankCapacityLiters: 45);
        Assert.Equal(2, preview.Warnings.Count);
    }

    [Fact]
    public void ReminderEvaluator_FlagsDueSoonAndOverdue_AndAdvancesRecurring()
    {
        var reminder = new Reminder
        {
            Title = "Oil Change",
            IntervalKm = 10000,
            IntervalMonths = 12,
            NextDueOdometerKm = 20000,
            NextDueDateUtc = BaseTime.AddDays(30),
            IsRecurring = true,
            IsEnabled = true
        };

        var ok = ReminderEvaluator.Evaluate(reminder, 18000, BaseTime);
        Assert.Equal(ReminderStatus.Ok, ok.Status);

        var soon = ReminderEvaluator.Evaluate(reminder, 19600, BaseTime);
        Assert.Equal(ReminderStatus.DueSoon, soon.Status);

        var overdue = ReminderEvaluator.Evaluate(reminder, 20150, BaseTime);
        Assert.Equal(ReminderStatus.Overdue, overdue.Status);

        ReminderEvaluator.MarkCompleted(reminder, 20150, BaseTime.AddDays(2));
        Assert.Equal(30150, reminder.NextDueOdometerKm);
        Assert.Equal(BaseTime.AddDays(2).AddMonths(12), reminder.NextDueDateUtc);
    }

    [Fact]
    public void BackupAndCsv_RoundTripCleanly()
    {
        var backup = new CarPulseBackup
        {
            Settings = new AppSettings { OwnerName = "Test", CurrencySymbol = "₹" },
            Vehicles = [new Vehicle { Id = "v1", Name = "Pulse Car" }],
            FuelEntries = [new FuelEntry { Id = "f1", VehicleId = "v1", OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 30, PricePerLiter = 100, TotalCost = 3000, StationName = "Shell, Highway", Notes = "Said \"full\"" }],
            ExpenseEntries = [new ExpenseEntry { Id = "e1", VehicleId = "v1", Group = ExpenseGroup.Part, CategoryName = "Battery", Title = "Amaron Pro", TotalCost = 5500, OccurredAtUtc = BaseTime }],
            Categories = ExpenseCategory.CreateDefaults(),
            Reminders = [new Reminder { Id = "r1", VehicleId = "v1", Title = "PUC" }]
        };

        var json = BackupService.Serialize(backup);
        var restored = BackupService.Deserialize(json);
        Assert.Equal("Pulse Car", restored.Vehicles[0].Name);
        Assert.Equal("Shell, Highway", restored.FuelEntries[0].StationName);

        var fuelCsv = CsvExportService.ExportFuelCsv(backup.FuelEntries, backup.Settings);
        Assert.Contains("\"Shell, Highway\"", fuelCsv);
        Assert.Contains("\"Said \"\"full\"\"\"", fuelCsv);

        var expCsv = CsvExportService.ExportExpensesCsv(backup.ExpenseEntries, backup.Settings);
        Assert.Contains("Amaron Pro", expCsv);
    }
}
