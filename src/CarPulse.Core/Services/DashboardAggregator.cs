using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed record ChartPoint(DateTime DateLocal, string Label, double Value);

public sealed record MonthlySpendBar(string Label, double FuelCost, double ServiceAndPartsCost, double OtherCost)
{
    public double Total => FuelCost + ServiceAndPartsCost + OtherCost;
}

public sealed class ComparisonBucket
{
    public double ThisMonth { get; init; }
    public double PreviousMonth { get; init; }
    public double ThisYear { get; init; }
    public double PreviousYear { get; init; }
    public double AllTime { get; init; }
}

public sealed class DashboardSummary
{
    public DashboardPeriod Period { get; init; }
    public double? LatestKmPerLiter { get; init; }
    public double? WeightedAvgKmPerLiter { get; init; }
    public bool IsEstimatedAverage { get; init; }
    public double? BestKmPerLiter { get; init; }
    public double? WorstKmPerLiter { get; init; }
    public double? DeltaKmPerLiterVsAverage =>
        LatestKmPerLiter.HasValue && WeightedAvgKmPerLiter.HasValue
            ? LatestKmPerLiter.Value - WeightedAvgKmPerLiter.Value
            : null;

    public double TotalFuelCost { get; init; }
    public double TotalServiceCost { get; init; }
    public double TotalPartsCost { get; init; }
    public double TotalOtherCost { get; init; }
    public double TotalSpend => TotalFuelCost + TotalServiceCost + TotalPartsCost + TotalOtherCost;
    public double? PreviousPeriodSpend { get; init; }

    public double DistanceDrivenKm { get; init; }
    public double? LatestOdometerKm { get; init; }
    public double? FuelCostPerKm { get; init; }
    public double? TotalCostPerKm { get; init; }

    public int FillUpCount { get; init; }
    public int ExpenseCount { get; init; }
    public double TotalFuelVolumeLiters { get; init; }
    public double? MinFillVolumeLiters { get; init; }
    public double? MaxFillVolumeLiters { get; init; }
    public double? AvgPricePerLiter { get; init; }

    public FuelEntry? LastFillUp { get; init; }
    public double? LastPriceDeltaPerLiter { get; init; }
    public int? DaysSinceLastFillUp { get; init; }

    // Year-over-year & Month-over-month comparison buckets
    public ComparisonBucket TotalCostCompare { get; init; } = new();
    public ComparisonBucket FuelCostCompare { get; init; } = new();
    public ComparisonBucket NonFuelCostCompare { get; init; } = new();
    public ComparisonBucket FillUpCountCompare { get; init; } = new();
    public ComparisonBucket FuelVolumeCompare { get; init; } = new();

    public List<ChartPoint> EfficiencySeries { get; init; } = [];
    public List<ChartPoint> PriceSeries { get; init; } = [];
    public List<MonthlySpendBar> MonthlySpendSeries { get; init; } = [];
}

public static class DashboardAggregator
{
    public static DashboardSummary Build(
        Vehicle? vehicle,
        IEnumerable<FuelEntry> allFuelEntries,
        IEnumerable<ExpenseEntry> allExpenses,
        DashboardPeriod period,
        DateTime nowUtc,
        IEnumerable<TripEntry>? trips = null)
    {
        var nowLocal = nowUtc.ToLocalTime();
        var (startUtc, prevStartUtc, prevEndUtc) = GetPeriodBoundsUtc(period, nowLocal);

        var sortedFuel = FuelEfficiencyCalculator.Recalculate(allFuelEntries)
            .OrderBy(e => e.OccurredAtUtc)
            .ThenBy(e => e.OdometerKm)
            .ToList();

        var expenses = allExpenses.ToList();

        var periodFuel = startUtc.HasValue
            ? sortedFuel.Where(e => e.OccurredAtUtc >= startUtc.Value).ToList()
            : sortedFuel;

        var periodExpenses = startUtc.HasValue
            ? expenses.Where(e => e.OccurredAtUtc >= startUtc.Value).ToList()
            : expenses;

        double? prevPeriodSpend = null;
        if (prevStartUtc.HasValue && prevEndUtc.HasValue)
        {
            var pf = sortedFuel.Where(e => e.OccurredAtUtc >= prevStartUtc.Value && e.OccurredAtUtc < prevEndUtc.Value).Sum(e => e.TotalCost);
            var pe = expenses.Where(e => e.OccurredAtUtc >= prevStartUtc.Value && e.OccurredAtUtc < prevEndUtc.Value).Sum(e => e.TotalCost);
            prevPeriodSpend = pf + pe;
        }

        var effFuel = (vehicle?.IsBiFuel == true &&
                       periodFuel.Select(e => e.TankNumber <= 0 ? 1 : e.TankNumber).Distinct().Count() > 1)
            ? periodFuel.Where(e => (e.TankNumber <= 0 ? 1 : e.TankNumber) == 1).ToList()
            : periodFuel;

        var validSpans = effFuel
            .Where(e => e.ComputedKmPerLiter is > 0 && e.ComputedSpanDistanceKm is > 0 && e.ComputedSpanVolumeLiters is > 0)
            .ToList();

        double? weightedAvg = null;
        bool isEstimatedAvg = false;
        double? best = null;
        double? worst = null;
        double? latestEff = null;
        double? spanFuelCostPerKm = null;

        if (validSpans.Count > 0)
        {
            var totalSpanDist = validSpans.Sum(e => e.ComputedSpanDistanceKm!.Value);
            var totalSpanVol = validSpans.Sum(e => e.ComputedSpanVolumeLiters!.Value);
            var totalSpanCost = validSpans.Sum(e => e.ComputedSpanCost ?? e.TotalCost);
            if (totalSpanVol > 0) weightedAvg = totalSpanDist / totalSpanVol;
            if (totalSpanDist > 0) spanFuelCostPerKm = totalSpanCost / totalSpanDist;
            best = validSpans.Max(e => e.ComputedKmPerLiter!.Value);
            worst = validSpans.Min(e => e.ComputedKmPerLiter!.Value);
            latestEff = validSpans.Last().ComputedKmPerLiter!.Value;
        }
        else if (effFuel.Count >= 2 &&
                 effFuel.Select(e => e.TankNumber <= 0 ? 1 : e.TankNumber).Distinct().Count() == 1)
        {
            // Fallback estimate when user logs partial fills (no full-to-full spans yet):
            // exclude the latest refill because the fuel just poured in hasn't been driven yet.
            var afterReset = GetSinceLastChainBreak(effFuel);
            if (afterReset.Count >= 2)
            {
                var dist = afterReset.Last().OdometerKm - afterReset.First().OdometerKm;
                var burnedFills = afterReset.SkipLast(1).ToList();
                var fuelUsed = burnedFills.Sum(e => e.VolumeLiters);
                var fuelCostUsed = burnedFills.Sum(e => e.TotalCost);
                if (dist > 0 && fuelUsed > 0)
                {
                    weightedAvg = dist / fuelUsed;
                    spanFuelCostPerKm = fuelCostUsed / dist;
                    isEstimatedAvg = true;
                }
            }
        }

        var lastFill = sortedFuel.LastOrDefault();
        var lastTank = lastFill != null ? (lastFill.TankNumber <= 0 ? 1 : lastFill.TankNumber) : 1;
        var prevFill = lastFill != null
            ? sortedFuel.Take(sortedFuel.Count - 1).LastOrDefault(e => (e.TankNumber <= 0 ? 1 : e.TankNumber) == lastTank)
            : null;
        double? priceDelta = lastFill != null && prevFill != null && lastFill.PricePerLiter > 0 && prevFill.PricePerLiter > 0
            ? lastFill.PricePerLiter - prevFill.PricePerLiter
            : null;

        var latestOdo = new List<double>();
        if (vehicle != null && vehicle.InitialOdometerKm > 0) latestOdo.Add(vehicle.InitialOdometerKm);
        if (lastFill != null) latestOdo.Add(lastFill.OdometerKm);
        latestOdo.AddRange(expenses.Where(e => e.OdometerKm.HasValue).Select(e => e.OdometerKm!.Value));
        if (trips != null)
            latestOdo.AddRange(trips.Where(t => t.EndOdometerKm.HasValue).Select(t => t.EndOdometerKm!.Value));
        double? currentOdometer = latestOdo.Count > 0 ? latestOdo.Max() : null;

        double distanceDriven = 0;
        var odoSamples = new List<double>();
        odoSamples.AddRange(periodFuel.Select(e => e.OdometerKm));
        odoSamples.AddRange(periodExpenses.Where(e => e.OdometerKm.HasValue).Select(e => e.OdometerKm!.Value));
        if (trips != null)
        {
            var periodTrips = startUtc.HasValue
                ? trips.Where(t => t.StartedAtUtc >= startUtc.Value)
                : trips;
            odoSamples.AddRange(periodTrips.Where(t => t.EndOdometerKm.HasValue).Select(t => t.EndOdometerKm!.Value));
        }

        if (period == DashboardPeriod.AllTime && vehicle != null && vehicle.InitialOdometerKm > 0 && currentOdometer.HasValue)
        {
            distanceDriven = Math.Max(0, currentOdometer.Value - vehicle.InitialOdometerKm);
        }
        else if (odoSamples.Count > 0)
        {
            var priorFuel = startUtc.HasValue
                ? sortedFuel.LastOrDefault(e => e.OccurredAtUtc < startUtc.Value)
                : null;
            var baselineOdo = priorFuel?.OdometerKm ?? odoSamples.Min();
            distanceDriven = Math.Max(0, odoSamples.Max() - baselineOdo);
        }

        var totalFuelCost = periodFuel.Sum(e => e.TotalCost);
        var totalFuelVol = periodFuel.Sum(e => e.VolumeLiters);
        var totalService = periodExpenses.Where(e => e.Group == ExpenseGroup.Service).Sum(e => e.TotalCost);
        var totalParts = periodExpenses.Where(e => e.Group == ExpenseGroup.Part).Sum(e => e.TotalCost);
        var totalOther = periodExpenses.Where(e => e.Group == ExpenseGroup.Other).Sum(e => e.TotalCost);
        var nonFuelTotal = totalService + totalParts + totalOther;
        var grandTotal = totalFuelCost + nonFuelTotal;

        double? fuelCostPerKm = spanFuelCostPerKm ?? (distanceDriven > 0 ? totalFuelCost / distanceDriven : (double?)null);
        double? totalCostPerKm = spanFuelCostPerKm.HasValue
            ? spanFuelCostPerKm.Value + (distanceDriven > 0 ? nonFuelTotal / distanceDriven : 0)
            : (distanceDriven > 0 ? grandTotal / distanceDriven : (double?)null);
        var avgPricePerLiter = totalFuelVol > 0 ? totalFuelCost / totalFuelVol : (double?)null;

        var minFill = periodFuel.Count > 0 ? periodFuel.Min(e => e.VolumeLiters) : (double?)null;
        var maxFill = periodFuel.Count > 0 ? periodFuel.Max(e => e.VolumeLiters) : (double?)null;

        // Comparison buckets (independent of active period chip for Stats page)
        var thisMonthStart = new DateTime(nowLocal.Year, nowLocal.Month, 1);
        var prevMonthStart = thisMonthStart.AddMonths(-1);
        var thisYearStart = new DateTime(nowLocal.Year, 1, 1);
        var prevYearStart = new DateTime(nowLocal.Year - 1, 1, 1);

        bool InRange(DateTime utc, DateTime s, DateTime e)
        {
            var l = utc.ToLocalTime();
            return l >= s && l < e;
        }

        var fuelCostCompare = new ComparisonBucket
        {
            ThisMonth = sortedFuel.Where(f => InRange(f.OccurredAtUtc, thisMonthStart, thisMonthStart.AddMonths(1))).Sum(f => f.TotalCost),
            PreviousMonth = sortedFuel.Where(f => InRange(f.OccurredAtUtc, prevMonthStart, thisMonthStart)).Sum(f => f.TotalCost),
            ThisYear = sortedFuel.Where(f => InRange(f.OccurredAtUtc, thisYearStart, thisYearStart.AddYears(1))).Sum(f => f.TotalCost),
            PreviousYear = sortedFuel.Where(f => InRange(f.OccurredAtUtc, prevYearStart, thisYearStart)).Sum(f => f.TotalCost),
            AllTime = sortedFuel.Sum(f => f.TotalCost)
        };

        var nonFuelCompare = new ComparisonBucket
        {
            ThisMonth = expenses.Where(x => InRange(x.OccurredAtUtc, thisMonthStart, thisMonthStart.AddMonths(1))).Sum(x => x.TotalCost),
            PreviousMonth = expenses.Where(x => InRange(x.OccurredAtUtc, prevMonthStart, thisMonthStart)).Sum(x => x.TotalCost),
            ThisYear = expenses.Where(x => InRange(x.OccurredAtUtc, thisYearStart, thisYearStart.AddYears(1))).Sum(x => x.TotalCost),
            PreviousYear = expenses.Where(x => InRange(x.OccurredAtUtc, prevYearStart, thisYearStart)).Sum(x => x.TotalCost),
            AllTime = expenses.Sum(x => x.TotalCost)
        };

        var totalCostCompare = new ComparisonBucket
        {
            ThisMonth = fuelCostCompare.ThisMonth + nonFuelCompare.ThisMonth,
            PreviousMonth = fuelCostCompare.PreviousMonth + nonFuelCompare.PreviousMonth,
            ThisYear = fuelCostCompare.ThisYear + nonFuelCompare.ThisYear,
            PreviousYear = fuelCostCompare.PreviousYear + nonFuelCompare.PreviousYear,
            AllTime = fuelCostCompare.AllTime + nonFuelCompare.AllTime
        };

        var fillCountCompare = new ComparisonBucket
        {
            ThisMonth = sortedFuel.Count(f => InRange(f.OccurredAtUtc, thisMonthStart, thisMonthStart.AddMonths(1))),
            PreviousMonth = sortedFuel.Count(f => InRange(f.OccurredAtUtc, prevMonthStart, thisMonthStart)),
            ThisYear = sortedFuel.Count(f => InRange(f.OccurredAtUtc, thisYearStart, thisYearStart.AddYears(1))),
            PreviousYear = sortedFuel.Count(f => InRange(f.OccurredAtUtc, prevYearStart, thisYearStart)),
            AllTime = sortedFuel.Count
        };

        var volCompare = new ComparisonBucket
        {
            ThisMonth = sortedFuel.Where(f => InRange(f.OccurredAtUtc, thisMonthStart, thisMonthStart.AddMonths(1))).Sum(f => f.VolumeLiters),
            PreviousMonth = sortedFuel.Where(f => InRange(f.OccurredAtUtc, prevMonthStart, thisMonthStart)).Sum(f => f.VolumeLiters),
            ThisYear = sortedFuel.Where(f => InRange(f.OccurredAtUtc, thisYearStart, thisYearStart.AddYears(1))).Sum(f => f.VolumeLiters),
            PreviousYear = sortedFuel.Where(f => InRange(f.OccurredAtUtc, prevYearStart, thisYearStart)).Sum(f => f.VolumeLiters),
            AllTime = sortedFuel.Sum(f => f.VolumeLiters)
        };

        var efficiencySeries = validSpans
            .TakeLast(16)
            .Select(e =>
            {
                var local = e.OccurredAtUtc.ToLocalTime();
                return new ChartPoint(local, local.ToString("dd MMM"), e.ComputedKmPerLiter!.Value);
            })
            .ToList();

        var priceSeries = effFuel
            .Where(e => e.PricePerLiter > 0)
            .TakeLast(16)
            .Select(e =>
            {
                var local = e.OccurredAtUtc.ToLocalTime();
                return new ChartPoint(local, local.ToString("dd MMM"), e.PricePerLiter);
            })
            .ToList();

        var monthlyBars = new List<MonthlySpendBar>();
        for (int i = 5; i >= 0; i--)
        {
            var mStartLocal = thisMonthStart.AddMonths(-i);
            var mEndLocal = mStartLocal.AddMonths(1);

            var fCost = sortedFuel.Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal)).Sum(e => e.TotalCost);
            var sAndPCost = expenses
                .Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal) && (e.Group == ExpenseGroup.Service || e.Group == ExpenseGroup.Part))
                .Sum(e => e.TotalCost);
            var oCost = expenses
                .Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal) && e.Group == ExpenseGroup.Other)
                .Sum(e => e.TotalCost);

            monthlyBars.Add(new MonthlySpendBar(mStartLocal.ToString("MMM"), fCost, sAndPCost, oCost));
        }

        int? daysAgo = lastFill != null
            ? Math.Max(0, (nowLocal.Date - lastFill.OccurredAtUtc.ToLocalTime().Date).Days)
            : null;

        return new DashboardSummary
        {
            Period = period,
            LatestKmPerLiter = latestEff,
            WeightedAvgKmPerLiter = weightedAvg,
            IsEstimatedAverage = isEstimatedAvg,
            BestKmPerLiter = best,
            WorstKmPerLiter = worst,
            TotalFuelCost = totalFuelCost,
            TotalServiceCost = totalService,
            TotalPartsCost = totalParts,
            TotalOtherCost = totalOther,
            PreviousPeriodSpend = prevPeriodSpend,
            DistanceDrivenKm = distanceDriven,
            LatestOdometerKm = currentOdometer,
            FuelCostPerKm = fuelCostPerKm,
            TotalCostPerKm = totalCostPerKm,
            FillUpCount = periodFuel.Count,
            ExpenseCount = periodExpenses.Count,
            TotalFuelVolumeLiters = totalFuelVol,
            MinFillVolumeLiters = minFill,
            MaxFillVolumeLiters = maxFill,
            AvgPricePerLiter = avgPricePerLiter,
            LastFillUp = lastFill,
            LastPriceDeltaPerLiter = priceDelta,
            DaysSinceLastFillUp = daysAgo,
            TotalCostCompare = totalCostCompare,
            FuelCostCompare = fuelCostCompare,
            NonFuelCostCompare = nonFuelCompare,
            FillUpCountCompare = fillCountCompare,
            FuelVolumeCompare = volCompare,
            EfficiencySeries = efficiencySeries,
            PriceSeries = priceSeries,
            MonthlySpendSeries = monthlyBars
        };
    }

    private static List<FuelEntry> GetSinceLastChainBreak(List<FuelEntry> ordered)
    {
        var idx = ordered.FindLastIndex(e => e.IsMissedFill);
        return idx >= 0 ? ordered.Skip(idx).ToList() : ordered;
    }

    public static (DateTime? StartUtc, DateTime? PrevStartUtc, DateTime? PrevEndUtc) GetPeriodBoundsUtc(
        DashboardPeriod period,
        DateTime nowLocal)
    {
        switch (period)
        {
            case DashboardPeriod.ThisMonth:
                var ms = DateTime.SpecifyKind(new DateTime(nowLocal.Year, nowLocal.Month, 1), DateTimeKind.Local).ToUniversalTime();
                var pms = DateTime.SpecifyKind(new DateTime(nowLocal.Year, nowLocal.Month, 1).AddMonths(-1), DateTimeKind.Local).ToUniversalTime();
                return (ms, pms, ms);
            case DashboardPeriod.Last3Months:
                var s3 = DateTime.SpecifyKind(nowLocal.Date.AddMonths(-3), DateTimeKind.Local).ToUniversalTime();
                var p3 = DateTime.SpecifyKind(nowLocal.Date.AddMonths(-6), DateTimeKind.Local).ToUniversalTime();
                return (s3, p3, s3);
            case DashboardPeriod.Last6Months:
                var s6 = DateTime.SpecifyKind(nowLocal.Date.AddMonths(-6), DateTimeKind.Local).ToUniversalTime();
                var p6 = DateTime.SpecifyKind(nowLocal.Date.AddMonths(-12), DateTimeKind.Local).ToUniversalTime();
                return (s6, p6, s6);
            case DashboardPeriod.ThisYear:
                var ys = DateTime.SpecifyKind(new DateTime(nowLocal.Year, 1, 1), DateTimeKind.Local).ToUniversalTime();
                var pys = DateTime.SpecifyKind(new DateTime(nowLocal.Year - 1, 1, 1), DateTimeKind.Local).ToUniversalTime();
                return (ys, pys, ys);
            default:
                return (null, null, null);
        }
    }
}
