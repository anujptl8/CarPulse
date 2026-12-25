using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV21Tests
{
    [Fact]
    public void Dashboard_AllPartialFills_ComputesEstimatedAverageAndPriceDelta()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = new DateTime(2026, 10, 3, 10, 0, 0, DateTimeKind.Utc), OdometerKm = 59309, VolumeLiters = 27.18, PricePerLiter = 99.37, TotalCost = 2700.88, IsFullTank = false },
            new() { Id = "2", OccurredAtUtc = new DateTime(2026, 11, 22, 10, 0, 0, DateTimeKind.Utc), OdometerKm = 59951, VolumeLiters = 9.06, PricePerLiter = 99.37, TotalCost = 900.00, IsFullTank = false },
            new() { Id = "3", OccurredAtUtc = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc), OdometerKm = 60100, VolumeLiters = 10.20, PricePerLiter = 98.00, TotalCost = 1000.00, IsFullTank = false }
        };

        var summary = DashboardAggregator.Build(null, entries, [], DashboardPeriod.AllTime, new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc));

        Assert.True(summary.IsEstimatedAverage);
        Assert.NotNull(summary.WeightedAvgKmPerLiter);
        // Excludes latest unburned refill (10.20 L / ₹1000): (60100 - 59309) / (27.18 + 9.06) = 791 / 36.24 ≈ 21.827 km/L
        Assert.Equal((60100.0 - 59309.0) / (27.18 + 9.06), summary.WeightedAvgKmPerLiter!.Value, 3);
        Assert.Equal((2700.88 + 900.00) / (60100.0 - 59309.0), summary.FuelCostPerKm!.Value, 3);
        Assert.Equal(9.06, summary.MinFillVolumeLiters!.Value, 2);
        Assert.Equal(27.18, summary.MaxFillVolumeLiters!.Value, 2);
        Assert.Equal(-1.37, summary.LastPriceDeltaPerLiter!.Value, 2);
        Assert.Equal(1000.00, summary.FuelCostCompare.ThisMonth, 2);
        Assert.Equal(900.00, summary.FuelCostCompare.PreviousMonth, 2);
        Assert.Equal(4600.88, summary.FuelCostCompare.ThisYear, 2);
        Assert.Equal(0.0, summary.FuelCostCompare.PreviousYear, 2);
        Assert.Equal(3, summary.FillUpCountCompare.ThisYear);
    }

    [Fact]
    public void Dashboard_PartialFills_ExcludesUnburnedLatestRefillEvenWhenAmountChanges()
    {
        var entries = new List<FuelEntry>();
        var baseTime = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 9; i++)
        {
            entries.Add(new FuelEntry
            {
                Id = (i + 1).ToString(),
                OccurredAtUtc = baseTime.AddDays(i * 10),
                OdometerKm = i * 200,
                VolumeLiters = 10,
                PricePerLiter = 100,
                TotalCost = 1000,
                IsFullTank = false
            });
        }
        // 10th refill at 1800 km with a DIFFERENT amount (₹2500 / 25 L) — not burned yet!
        entries.Add(new FuelEntry
        {
            Id = "10",
            OccurredAtUtc = baseTime.AddDays(90),
            OdometerKm = 1800,
            VolumeLiters = 25,
            PricePerLiter = 100,
            TotalCost = 2500,
            IsFullTank = false
        });

        var summary = DashboardAggregator.Build(null, entries, [], DashboardPeriod.AllTime, baseTime.AddDays(91));

        Assert.True(summary.IsEstimatedAverage);
        Assert.Equal(11500, summary.TotalFuelCost, 2); // Total money spent still includes 10th refill
        Assert.Equal(20.0, summary.WeightedAvgKmPerLiter!.Value, 4); // 1800 km / 90 L = 20 km/L (ignores unburned 25 L)
        Assert.Equal(5.0, summary.FuelCostPerKm!.Value, 4); // ₹9000 / 1800 km = ₹5.00/km
        Assert.Equal(5.0, summary.TotalCostPerKm!.Value, 4);
    }

    [Fact]
    public void ReminderEvaluator_HonorsCustomLeadThresholds()
    {
        var rem = new Reminder
        {
            Title = "PUC",
            NextDueOdometerKm = 61000,
            NextDueDateUtc = new DateTime(2027, 1, 20, 0, 0, 0, DateTimeKind.Utc),
            IsEnabled = true
        };
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

        var defaultEval = ReminderEvaluator.Evaluate(rem, 60100, now);
        Assert.Equal(ReminderStatus.Ok, defaultEval.Status); // 900 km > 500, 27 d > 14

        var customEval = ReminderEvaluator.Evaluate(rem, 60100, now, dueSoonKmThreshold: 1000, dueSoonDaysThreshold: 30);
        Assert.Equal(ReminderStatus.DueSoon, customEval.Status);
    }
}
