using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed record ChartPoint(DateTime DateLocal, string Label, double Value);

public sealed record MonthlySpendBar(string Label, double FuelCost, double ServiceAndPartsCost, double OtherCost, double UpgradeCost = 0)
{
    public double Total => FuelCost + ServiceAndPartsCost + OtherCost + UpgradeCost;
}

public sealed record HistogramBucket(string Label, int Count);

public sealed record StationPriceStat(string StationName, int Visits, double AvgPricePerLiter, double TotalSpend);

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
    public bool IsEfficiencySeriesEstimated { get; init; }
    public double? BestKmPerLiter { get; init; }
    public double? WorstKmPerLiter { get; init; }
    public double? MedianKmPerLiter { get; init; }
    public double? RecentAvgKmPerLiter { get; init; }
    public double? EffStdDevKmPerLiter { get; init; }
    public double? DeltaKmPerLiterVsAverage =>
        LatestKmPerLiter.HasValue && WeightedAvgKmPerLiter.HasValue
            ? LatestKmPerLiter.Value - WeightedAvgKmPerLiter.Value
            : null;

    public double TotalFuelCost { get; init; }
    public double TotalServiceCost { get; init; }
    public double TotalPartsCost { get; init; }
    public double TotalUpgradeCost { get; init; }
    public double TotalOtherCost { get; init; }
    public double TotalSpend => TotalFuelCost + TotalServiceCost + TotalPartsCost + TotalUpgradeCost + TotalOtherCost;
    public double? PreviousPeriodSpend { get; init; }

    public double DistanceDrivenKm { get; init; }
    public double? LatestOdometerKm { get; init; }
    public double? FuelCostPerKm { get; init; }
    public double? ServiceCostPerKm { get; init; }
    public double? OtherCostPerKm { get; init; }
    public double? TotalCostPerKm { get; init; }

    public int FillUpCount { get; init; }
    public int ExpenseCount { get; init; }
    public double TotalFuelVolumeLiters { get; init; }
    public double? AvgFillVolumeLiters { get; init; }
    public double? MinFillVolumeLiters { get; init; }
    public double? MaxFillVolumeLiters { get; init; }
    public double? AvgPricePerLiter { get; init; }
    public double? MinPricePerLiter { get; init; }
    public double? MaxPricePerLiter { get; init; }

    public double? AvgDaysBetweenFills { get; init; }
    public int? MinDaysBetweenFills { get; init; }
    public int? MaxDaysBetweenFills { get; init; }
    public double? MinDistanceBetweenFillsKm { get; init; }
    public double? MaxDistanceBetweenFillsKm { get; init; }

    public double? AvgDailyKm { get; init; }
    public double? ProjectedAnnualKm { get; init; }
    public double? AvgMonthlyTotalCost { get; init; }
    public double? AvgMonthlyFuelCost { get; init; }
    public double? AvgMonthlyNonFuelCost { get; init; }
    public double? ProjectedAnnualCost { get; init; }
    public string MostExpensiveMonthLabel { get; init; } = string.Empty;
    public double MostExpensiveMonthCost { get; init; }
    public string TopExpenseTitle { get; init; } = string.Empty;
    public double TopExpenseCost { get; init; }
    public double? AvgExpenseCost { get; init; }
    public string TopStationName { get; init; } = string.Empty;
    public int TopStationVisits { get; init; }
    public string TopVendorName { get; init; } = string.Empty;
    public int TopVendorVisits { get; init; }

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
    public List<(string Label, double Value)> MonthlyCostPerKmSeries { get; init; } = [];
    public List<ChartPoint> CumulativeCostSeries { get; init; } = [];
    public List<HistogramBucket> EfficiencyHistogram { get; init; } = [];
    public List<(string Label, double Value)> DayOfWeekRefuelCounts { get; init; } = [];
    public List<StationPriceStat> StationPriceStats { get; init; } = [];
    public List<TagEfficiencyStat> TagStats { get; init; } = [];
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
        var tripList = trips?.ToList() ?? [];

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

        // Efficiency trend series: use exact full-to-full spans when >= 2 exist,
        // otherwise fall back to forward refill-to-refill estimates so partial-fill users still see a trend.
        bool isEffSeriesEst = false;
        List<ChartPoint> efficiencySeries;
        if (validSpans.Count >= 2)
        {
            efficiencySeries = validSpans
                .TakeLast(16)
                .Select(e =>
                {
                    var local = e.OccurredAtUtc.ToLocalTime();
                    return new ChartPoint(local, local.ToString("dd MMM"), e.ComputedKmPerLiter!.Value);
                })
                .ToList();
        }
        else if (effFuel.Select(e => e.TankNumber <= 0 ? 1 : e.TankNumber).Distinct().Count() == 1 && effFuel.Count >= 2)
        {
            var fwdMap = FuelEfficiencyCalculator.ComputeForwardEfficiencyByEntryId(effFuel);
            var estPoints = effFuel
                .Select(e => (Entry: e, Fwd: fwdMap.TryGetValue(e.Id, out var f) ? f : null))
                .Where(x => x.Fwd is { IsLatest: false, IsChainBreakBeforeNext: false, KmPerLiter: > 0 })
                .TakeLast(16)
                .Select(x =>
                {
                    var local = x.Entry.OccurredAtUtc.ToLocalTime();
                    return new ChartPoint(local, local.ToString("dd MMM"), x.Fwd!.KmPerLiter!.Value);
                })
                .ToList();

            if (estPoints.Count > 0)
            {
                efficiencySeries = estPoints;
                isEffSeriesEst = true;
            }
            else
            {
                efficiencySeries = validSpans
                    .Select(e =>
                    {
                        var local = e.OccurredAtUtc.ToLocalTime();
                        return new ChartPoint(local, local.ToString("dd MMM"), e.ComputedKmPerLiter!.Value);
                    })
                    .ToList();
            }
        }
        else
        {
            efficiencySeries = validSpans
                .Select(e =>
                {
                    var local = e.OccurredAtUtc.ToLocalTime();
                    return new ChartPoint(local, local.ToString("dd MMM"), e.ComputedKmPerLiter!.Value);
                })
                .ToList();
        }

        // Statistical spread for efficiency (prefer exact spans, fall back to estimated series values)
        var effSamples = validSpans.Count > 0
            ? validSpans.Select(e => e.ComputedKmPerLiter!.Value).ToList()
            : efficiencySeries.Select(p => p.Value).ToList();

        double? medianEff = null;
        double? recentAvgEff = null;
        double? stdDevEff = null;
        if (effSamples.Count > 0)
        {
            var sortedEff = effSamples.OrderBy(x => x).ToList();
            var mid = sortedEff.Count / 2;
            medianEff = sortedEff.Count % 2 == 1
                ? sortedEff[mid]
                : (sortedEff[mid - 1] + sortedEff[mid]) / 2.0;

            recentAvgEff = effSamples.TakeLast(3).Average();
            if (effSamples.Count >= 2)
            {
                var mean = effSamples.Average();
                var variance = effSamples.Sum(x => (x - mean) * (x - mean)) / effSamples.Count;
                stdDevEff = Math.Sqrt(variance);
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
        latestOdo.AddRange(tripList.Where(t => t.EndOdometerKm.HasValue).Select(t => t.EndOdometerKm!.Value));
        double? currentOdometer = latestOdo.Count > 0 ? latestOdo.Max() : null;

        double distanceDriven = 0;
        var odoSamples = new List<double>();
        odoSamples.AddRange(periodFuel.Select(e => e.OdometerKm));
        odoSamples.AddRange(periodExpenses.Where(e => e.OdometerKm.HasValue).Select(e => e.OdometerKm!.Value));
        var periodTrips = startUtc.HasValue
            ? tripList.Where(t => t.StartedAtUtc >= startUtc.Value)
            : tripList;
        odoSamples.AddRange(periodTrips.Where(t => t.EndOdometerKm.HasValue).Select(t => t.EndOdometerKm!.Value));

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
        var totalUpgrades = periodExpenses.Where(e => e.Group == ExpenseGroup.Upgrade).Sum(e => e.TotalCost);
        var totalOther = periodExpenses.Where(e => e.Group == ExpenseGroup.Other).Sum(e => e.TotalCost);
        var nonFuelTotal = totalService + totalParts + totalUpgrades + totalOther;
        var grandTotal = totalFuelCost + nonFuelTotal;

        double? fuelCostPerKm = spanFuelCostPerKm ?? (distanceDriven > 0 ? totalFuelCost / distanceDriven : (double?)null);
        double? serviceCostPerKm = distanceDriven > 0 ? (totalService + totalParts) / distanceDriven : (double?)null;
        double? otherCostPerKm = distanceDriven > 0 ? totalOther / distanceDriven : (double?)null;
        double? totalCostPerKm = spanFuelCostPerKm.HasValue
            ? spanFuelCostPerKm.Value + (distanceDriven > 0 ? nonFuelTotal / distanceDriven : 0)
            : (distanceDriven > 0 ? grandTotal / distanceDriven : (double?)null);
        var avgPricePerLiter = totalFuelVol > 0 ? totalFuelCost / totalFuelVol : (double?)null;

        var priceList = effFuel.Where(e => e.PricePerLiter > 0).Select(e => e.PricePerLiter).ToList();
        var minPrice = priceList.Count > 0 ? priceList.Min() : (double?)null;
        var maxPrice = priceList.Count > 0 ? priceList.Max() : (double?)null;

        var avgFill = periodFuel.Count > 0 ? periodFuel.Average(e => e.VolumeLiters) : (double?)null;
        var minFill = periodFuel.Count > 0 ? periodFuel.Min(e => e.VolumeLiters) : (double?)null;
        var maxFill = periodFuel.Count > 0 ? periodFuel.Max(e => e.VolumeLiters) : (double?)null;

        // Gaps between consecutive refills (per tank so bi-fuel never mixes)
        var dayGaps = new List<int>();
        var distGaps = new List<double>();
        foreach (var tg in sortedFuel.GroupBy(e => e.TankNumber <= 0 ? 1 : e.TankNumber))
        {
            var ord = tg.OrderBy(e => e.OccurredAtUtc).ThenBy(e => e.OdometerKm).ToList();
            for (int i = 1; i < ord.Count; i++)
            {
                var dg = (ord[i].OccurredAtUtc.ToLocalTime().Date - ord[i - 1].OccurredAtUtc.ToLocalTime().Date).Days;
                if (dg >= 0) dayGaps.Add(dg);
                var dk = ord[i].OdometerKm - ord[i - 1].OdometerKm;
                if (dk > 0 && !ord[i].IsMissedFill) distGaps.Add(dk);
            }
        }

        // Driving pace & monthly averages
        var avgDailyKm = ReminderEvaluator.ComputeAverageDailyKm(sortedFuel, expenses, tripList, nowUtc);
        var projectedAnnualKm = avgDailyKm.HasValue ? avgDailyKm.Value * 365.0 : (double?)null;

        var allDates = sortedFuel.Select(e => e.OccurredAtUtc)
            .Concat(expenses.Select(e => e.OccurredAtUtc))
            .OrderBy(d => d)
            .ToList();
        double activeMonths = 1.0;
        if (allDates.Count >= 2)
        {
            var spanDays = Math.Max(30.0, (nowUtc - allDates[0]).TotalDays);
            activeMonths = Math.Max(1.0, spanDays / 30.4375);
        }
        var allTimeFuel = sortedFuel.Sum(e => e.TotalCost);
        var allTimeNonFuel = expenses.Sum(e => e.TotalCost);
        var allTimeTotal = allTimeFuel + allTimeNonFuel;
        double? avgMoTotal = allDates.Count > 0 ? allTimeTotal / activeMonths : null;
        double? avgMoFuel = allDates.Count > 0 ? allTimeFuel / activeMonths : null;
        double? avgMoNonFuel = allDates.Count > 0 ? allTimeNonFuel / activeMonths : null;
        double? projAnnualCost = avgMoTotal.HasValue ? avgMoTotal.Value * 12.0 : null;

        // Most expensive month (last 12 months / all time)
        var byMonth = sortedFuel.Select(f => (Key: f.OccurredAtUtc.ToLocalTime().ToString("MMM yyyy"), Sort: new DateTime(f.OccurredAtUtc.ToLocalTime().Year, f.OccurredAtUtc.ToLocalTime().Month, 1), Cost: f.TotalCost))
            .Concat(expenses.Select(e => (Key: e.OccurredAtUtc.ToLocalTime().ToString("MMM yyyy"), Sort: new DateTime(e.OccurredAtUtc.ToLocalTime().Year, e.OccurredAtUtc.ToLocalTime().Month, 1), Cost: e.TotalCost)))
            .GroupBy(x => x.Sort)
            .Select(g => new { Label = g.First().Key, Total = g.Sum(x => x.Cost) })
            .OrderByDescending(x => x.Total)
            .FirstOrDefault();

        var topExp = periodExpenses.OrderByDescending(e => e.TotalCost).FirstOrDefault();
        var avgExp = periodExpenses.Count > 0 ? periodExpenses.Average(e => e.TotalCost) : (double?)null;

        var topStation = sortedFuel
            .Where(e => !string.IsNullOrWhiteSpace(e.StationName))
            .GroupBy(e => e.StationName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new { Name = g.First().StationName.Trim(), Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();

        var topVendor = expenses
            .Where(e => !string.IsNullOrWhiteSpace(e.VendorName))
            .GroupBy(e => e.VendorName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new { Name = g.First().VendorName.Trim(), Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();

        // Station price comparison
        var stationPriceStats = periodFuel
            .Where(e => !string.IsNullOrWhiteSpace(e.StationName) && e.PricePerLiter > 0)
            .GroupBy(e => e.StationName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new StationPriceStat(
                g.First().StationName.Trim(),
                g.Count(),
                g.Sum(x => x.TotalCost) / Math.Max(0.001, g.Sum(x => x.VolumeLiters)),
                g.Sum(x => x.TotalCost)))
            .OrderByDescending(x => x.Visits)
            .ThenBy(x => x.AvgPricePerLiter)
            .Take(6)
            .ToList();

        // Comparison buckets (independent of active period chip for Stats page)
        var thisMonthStart = new DateTime(nowLocal.Year, nowLocal.Month, 1);
        var prevMonthStart = thisMonthStart.AddMonths(-1);
        var thisYearStart = new DateTime(nowLocal.Year, 1, 1);
        var prevYearStart = new DateTime(nowLocal.Year - 1, 1, 1);

        static bool InRange(DateTime utc, DateTime s, DateTime e)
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
            AllTime = allTimeFuel
        };

        var nonFuelCompare = new ComparisonBucket
        {
            ThisMonth = expenses.Where(x => InRange(x.OccurredAtUtc, thisMonthStart, thisMonthStart.AddMonths(1))).Sum(x => x.TotalCost),
            PreviousMonth = expenses.Where(x => InRange(x.OccurredAtUtc, prevMonthStart, thisMonthStart)).Sum(x => x.TotalCost),
            ThisYear = expenses.Where(x => InRange(x.OccurredAtUtc, thisYearStart, thisYearStart.AddYears(1))).Sum(x => x.TotalCost),
            PreviousYear = expenses.Where(x => InRange(x.OccurredAtUtc, prevYearStart, thisYearStart)).Sum(x => x.TotalCost),
            AllTime = allTimeNonFuel
        };

        var totalCostCompare = new ComparisonBucket
        {
            ThisMonth = fuelCostCompare.ThisMonth + nonFuelCompare.ThisMonth,
            PreviousMonth = fuelCostCompare.PreviousMonth + nonFuelCompare.PreviousMonth,
            ThisYear = fuelCostCompare.ThisYear + nonFuelCompare.ThisYear,
            PreviousYear = fuelCostCompare.PreviousYear + nonFuelCompare.PreviousYear,
            AllTime = allTimeTotal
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
        var monthlyCostPerKm = new List<(string Label, double Value)>();
        var distSource = vehicle?.IsBiFuel == true
            ? sortedFuel.Where(f => (f.TankNumber <= 0 ? 1 : f.TankNumber) == 1).ToList()
            : sortedFuel;

        for (int i = 5; i >= 0; i--)
        {
            var mStartLocal = thisMonthStart.AddMonths(-i);
            var mEndLocal = mStartLocal.AddMonths(1);

            var fCost = sortedFuel.Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal)).Sum(e => e.TotalCost);
            var sAndPCost = expenses
                .Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal) && (e.Group == ExpenseGroup.Service || e.Group == ExpenseGroup.Part))
                .Sum(e => e.TotalCost);
            var uCost = expenses
                .Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal) && e.Group == ExpenseGroup.Upgrade)
                .Sum(e => e.TotalCost);
            var oCost = expenses
                .Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal) && e.Group == ExpenseGroup.Other)
                .Sum(e => e.TotalCost);

            var lbl = mStartLocal.ToString("MMM");
            monthlyBars.Add(new MonthlySpendBar(lbl, fCost, sAndPCost, oCost, uCost));

            var mKm = distSource
                .Where(e => InRange(e.OccurredAtUtc, mStartLocal, mEndLocal))
                .Sum(e => e.ComputedDistanceKm ?? 0);
            var mTot = fCost + sAndPCost + uCost + oCost;
            monthlyCostPerKm.Add((lbl, mKm > 0 ? mTot / mKm : 0));
        }

        // Cumulative ownership spend curve (chronological events, sampled down to <= 12 points)
        var spendEvents = periodFuel.Select(f => (Date: f.OccurredAtUtc.ToLocalTime(), Cost: f.TotalCost))
            .Concat(periodExpenses.Select(e => (Date: e.OccurredAtUtc.ToLocalTime(), Cost: e.TotalCost)))
            .OrderBy(x => x.Date)
            .ToList();

        var cumulativeSeries = new List<ChartPoint>();
        double running = 0;
        var rawCum = new List<ChartPoint>();
        foreach (var grp in spendEvents.GroupBy(x => x.Date.Date))
        {
            running += grp.Sum(x => x.Cost);
            rawCum.Add(new ChartPoint(grp.Key, grp.Key.ToString("dd MMM"), running));
        }
        if (rawCum.Count <= 12)
        {
            cumulativeSeries = rawCum;
        }
        else
        {
            for (int i = 0; i < 12; i++)
            {
                var idx = (int)Math.Round(i * (rawCum.Count - 1) / 11.0);
                cumulativeSeries.Add(rawCum[idx]);
            }
        }

        // Efficiency histogram (4–5 neat buckets)
        var histogram = new List<HistogramBucket>();
        if (effSamples.Count >= 2)
        {
            var minE = effSamples.Min();
            var maxE = effSamples.Max();
            if (maxE - minE < 0.5)
            {
                histogram.Add(new HistogramBucket($"{minE:0.#}", effSamples.Count));
            }
            else
            {
                const int bucketCount = 5;
                var width = (maxE - minE) / bucketCount;
                for (int b = 0; b < bucketCount; b++)
                {
                    var lo = minE + b * width;
                    var hi = b == bucketCount - 1 ? maxE + 0.0001 : lo + width;
                    var count = effSamples.Count(v => v >= lo && v < hi);
                    histogram.Add(new HistogramBucket($"{lo:0.#}–{(b == bucketCount - 1 ? maxE : lo + width):0.#}", count));
                }
            }
        }

        // Day-of-week refuel frequency (Mon -> Sun)
        var dowOrder = new[]
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
            DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
        };
        var dowLabels = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        var dowCounts = dowOrder
            .Select((d, i) => (dowLabels[i], (double)periodFuel.Count(f => f.OccurredAtUtc.ToLocalTime().DayOfWeek == d)))
            .ToList();

        // Condition analytics
        var tagStats = ConditionAnalytics.ComputeByTag(effFuel);

        int? daysAgo = lastFill != null
            ? Math.Max(0, (nowLocal.Date - lastFill.OccurredAtUtc.ToLocalTime().Date).Days)
            : null;

        return new DashboardSummary
        {
            Period = period,
            LatestKmPerLiter = latestEff,
            WeightedAvgKmPerLiter = weightedAvg,
            IsEstimatedAverage = isEstimatedAvg,
            IsEfficiencySeriesEstimated = isEffSeriesEst,
            BestKmPerLiter = best,
            WorstKmPerLiter = worst,
            MedianKmPerLiter = medianEff,
            RecentAvgKmPerLiter = recentAvgEff,
            EffStdDevKmPerLiter = stdDevEff,
            TotalFuelCost = totalFuelCost,
            TotalServiceCost = totalService,
            TotalPartsCost = totalParts,
            TotalUpgradeCost = totalUpgrades,
            TotalOtherCost = totalOther,
            PreviousPeriodSpend = prevPeriodSpend,
            DistanceDrivenKm = distanceDriven,
            LatestOdometerKm = currentOdometer,
            FuelCostPerKm = fuelCostPerKm,
            ServiceCostPerKm = serviceCostPerKm,
            OtherCostPerKm = otherCostPerKm,
            TotalCostPerKm = totalCostPerKm,
            FillUpCount = periodFuel.Count,
            ExpenseCount = periodExpenses.Count,
            TotalFuelVolumeLiters = totalFuelVol,
            AvgFillVolumeLiters = avgFill,
            MinFillVolumeLiters = minFill,
            MaxFillVolumeLiters = maxFill,
            AvgPricePerLiter = avgPricePerLiter,
            MinPricePerLiter = minPrice,
            MaxPricePerLiter = maxPrice,
            AvgDaysBetweenFills = dayGaps.Count > 0 ? dayGaps.Average() : null,
            MinDaysBetweenFills = dayGaps.Count > 0 ? dayGaps.Min() : null,
            MaxDaysBetweenFills = dayGaps.Count > 0 ? dayGaps.Max() : null,
            MinDistanceBetweenFillsKm = distGaps.Count > 0 ? distGaps.Min() : null,
            MaxDistanceBetweenFillsKm = distGaps.Count > 0 ? distGaps.Max() : null,
            AvgDailyKm = avgDailyKm,
            ProjectedAnnualKm = projectedAnnualKm,
            AvgMonthlyTotalCost = avgMoTotal,
            AvgMonthlyFuelCost = avgMoFuel,
            AvgMonthlyNonFuelCost = avgMoNonFuel,
            ProjectedAnnualCost = projAnnualCost,
            MostExpensiveMonthLabel = byMonth?.Label ?? string.Empty,
            MostExpensiveMonthCost = byMonth?.Total ?? 0,
            TopExpenseTitle = topExp?.Title ?? string.Empty,
            TopExpenseCost = topExp?.TotalCost ?? 0,
            AvgExpenseCost = avgExp,
            TopStationName = topStation?.Name ?? string.Empty,
            TopStationVisits = topStation?.Count ?? 0,
            TopVendorName = topVendor?.Name ?? string.Empty,
            TopVendorVisits = topVendor?.Count ?? 0,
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
            MonthlySpendSeries = monthlyBars,
            MonthlyCostPerKmSeries = monthlyCostPerKm,
            CumulativeCostSeries = cumulativeSeries,
            EfficiencyHistogram = histogram,
            DayOfWeekRefuelCounts = dowCounts,
            StationPriceStats = stationPriceStats,
            TagStats = tagStats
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
