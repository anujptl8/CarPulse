using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV36Tests
{
    private static readonly DateTime BaseTime = new(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ExpenseCategories_IncludesOtherService()
    {
        var defaults = ExpenseCategory.CreateDefaults();
        Assert.Contains(defaults, c => c.Id == "srv_other" && c.Group == ExpenseGroup.Service && c.Name == "Other Service");
    }

    [Fact]
    public void Dashboard_PartialFills_PopulatesEstimatedEfficiencySeriesAndStats()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 10000, VolumeLiters = 20, PricePerLiter = 100, TotalCost = 2000, IsFullTank = false, StationName = "Shell" },
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(10), OdometerKm = 10300, VolumeLiters = 15, PricePerLiter = 102, TotalCost = 1530, IsFullTank = false, StationName = "Shell" },
            new() { Id = "3", OccurredAtUtc = BaseTime.AddDays(22), OdometerKm = 10570, VolumeLiters = 25, PricePerLiter = 98, TotalCost = 2450, IsFullTank = false, StationName = "HP" },
            new() { Id = "4", OccurredAtUtc = BaseTime.AddDays(34), OdometerKm = 10970, VolumeLiters = 20, PricePerLiter = 99, TotalCost = 1980, IsFullTank = false, StationName = "IndianOil" }
        };
        var expenses = new List<ExpenseEntry>
        {
            new() { Id = "e1", Group = ExpenseGroup.Service, Title = "Oil Change", TotalCost = 3500, OccurredAtUtc = BaseTime.AddDays(15), VendorName = "Service Hub" }
        };

        var sum = DashboardAggregator.Build(null, entries, expenses, DashboardPeriod.AllTime, BaseTime.AddDays(40));

        // Partial-fill fallback populates EfficiencySeries (3 forward points: 1->2 = 15, 2->3 = 18, 3->4 = 16)
        Assert.True(sum.IsEfficiencySeriesEstimated);
        Assert.Equal(3, sum.EfficiencySeries.Count);
        Assert.Equal(15.0, sum.EfficiencySeries[0].Value, 3);
        Assert.Equal(18.0, sum.EfficiencySeries[1].Value, 3);
        Assert.Equal(16.0, sum.EfficiencySeries[2].Value, 3);

        // Statistical spread & new aggregations
        Assert.Equal(16.0, sum.MedianKmPerLiter!.Value, 3);
        Assert.NotNull(sum.EffStdDevKmPerLiter);
        Assert.NotNull(sum.AvgDailyKm);
        Assert.Equal(970.0 / 34.0, sum.AvgDailyKm!.Value, 2);
        Assert.Equal(20.0, sum.AvgFillVolumeLiters!.Value, 3);
        Assert.Equal(98.0, sum.MinPricePerLiter!.Value, 2);
        Assert.Equal(102.0, sum.MaxPricePerLiter!.Value, 2);
        Assert.True(sum.EfficiencyHistogram.Count > 0);
        Assert.Equal(4, sum.DayOfWeekRefuelCounts.Sum(x => x.Value));
        Assert.Equal("Oil Change", sum.TopExpenseTitle);
        Assert.Equal("Shell", sum.TopStationName);
        Assert.Equal(2, sum.TopStationVisits);
        Assert.Equal("Service Hub", sum.TopVendorName);
        Assert.True(sum.CumulativeCostSeries.Count >= 4);
        Assert.Equal(sum.TotalSpend, sum.CumulativeCostSeries[^1].Value, 2);
    }

    [Fact]
    public void ReminderEvaluator_ComputesProgress_WhicheverComesFirst_AndDrivingPace()
    {
        var fuel = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 10000, VolumeLiters = 30 },
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(30), OdometerKm = 13000, VolumeLiters = 30 }
        };
        var dailyKm = ReminderEvaluator.ComputeAverageDailyKm(fuel, nowUtc: BaseTime.AddDays(30));
        Assert.NotNull(dailyKm);
        Assert.Equal(100.0, dailyKm!.Value, 2); // 3000 km / 30 days

        var rem = new Reminder
        {
            Title = "Oil Change",
            IntervalKm = 10000,
            IntervalMonths = 12,
            LastCompletedOdometerKm = 10000,
            LastCompletedDateUtc = BaseTime,
            NextDueOdometerKm = 20000,
            NextDueDateUtc = BaseTime.AddMonths(12),
            IsRecurring = true,
            IsEnabled = true
        };

        var eval = ReminderEvaluator.Evaluate(rem, 15000, BaseTime.AddDays(50), DistanceUnit.Kilometers, 500, 14, avgDailyKm: dailyKm);
        Assert.Equal(0.5, eval.DistanceProgress!.Value, 3);
        Assert.Equal("Distance", eval.WinningTrigger); // 50 days left by distance vs ~315 days by time
        Assert.NotNull(eval.EstimatedDueDateUtc);
        Assert.Contains("Distance comes first", eval.PredictionText);
    }

    [Fact]
    public void ReminderEvaluator_Snooze_And_OneTimeComplete_And_Anchor()
    {
        var rem = new Reminder
        {
            Title = "PUC",
            IntervalKm = 5000,
            IntervalMonths = 6,
            IsRecurring = false,
            IsEnabled = true
        };

        ReminderEvaluator.ApplyLastServiceAnchor(rem, 20000, BaseTime);
        Assert.Equal(25000, rem.NextDueOdometerKm);
        Assert.Equal(BaseTime.AddMonths(6), rem.NextDueDateUtc);

        ReminderEvaluator.Snooze(rem, 1000, 14, currentOdometerKm: 25200, nowUtc: BaseTime.AddMonths(6));
        Assert.Equal(26200, rem.NextDueOdometerKm); // anchored from current 25200 (not old 25000)
        Assert.Equal(BaseTime.AddMonths(6).AddDays(14), rem.NextDueDateUtc);
        Assert.Equal(1, rem.SnoozeCount);

        ReminderEvaluator.MarkCompleted(rem, 26300, BaseTime.AddMonths(6).AddDays(10));
        Assert.True(rem.IsCompleted);
        Assert.False(rem.IsEnabled);
        Assert.Equal(0, rem.SnoozeCount);
    }
}
