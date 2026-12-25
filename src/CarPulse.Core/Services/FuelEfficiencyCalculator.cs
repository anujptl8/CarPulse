using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed class FuelEntryPreview
{
    public double? StepDistanceKm { get; init; }
    public double? SpanDistanceKm { get; init; }
    public double? SpanVolumeLiters { get; init; }
    public double? EstimatedKmPerLiter { get; init; }
    public double? EstimatedCostPerKm { get; init; }
    public string StatusNote { get; init; } = string.Empty;
    public List<string> Warnings { get; init; } = [];
}

public sealed record ForwardFuelEfficiency(
    double? KmPerLiter,
    double? DistanceKm,
    bool IsLatest,
    bool IsChainBreakBeforeNext);

public static class FuelEfficiencyCalculator
{
    /// <summary>
    /// Computes forward-looking refill efficiency per tank:
    /// (nextNewerOdo - currentOdo) / currentVolumeLiters.
    /// The latest entry in each tank has no newer refill, so IsLatest is true and KmPerLiter is null.
    /// </summary>
    public static Dictionary<string, ForwardFuelEfficiency> ComputeForwardEfficiencyByEntryId(IEnumerable<FuelEntry> entries)
    {
        var result = new Dictionary<string, ForwardFuelEfficiency>(StringComparer.Ordinal);
        foreach (var tankGroup in entries.GroupBy(e => e.TankNumber <= 0 ? 1 : e.TankNumber))
        {
            var ordered = tankGroup
                .OrderBy(e => e.OccurredAtUtc)
                .ThenBy(e => e.OdometerKm)
                .ThenBy(e => e.CreatedAtUtc)
                .ThenBy(e => e.Id, StringComparer.Ordinal)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                var cur = ordered[i];
                if (i == ordered.Count - 1)
                {
                    result[cur.Id] = new ForwardFuelEfficiency(null, null, IsLatest: true, IsChainBreakBeforeNext: false);
                    continue;
                }

                var next = ordered[i + 1];
                if (next.IsMissedFill)
                {
                    result[cur.Id] = new ForwardFuelEfficiency(null, null, IsLatest: false, IsChainBreakBeforeNext: true);
                    continue;
                }

                var dist = next.OdometerKm - cur.OdometerKm;
                if (dist > 0 && cur.VolumeLiters > 0)
                    result[cur.Id] = new ForwardFuelEfficiency(dist / cur.VolumeLiters, dist, IsLatest: false, IsChainBreakBeforeNext: false);
                else
                    result[cur.Id] = new ForwardFuelEfficiency(null, null, IsLatest: false, IsChainBreakBeforeNext: false);
            }
        }
        return result;
    }

    public static List<FuelEntry> Recalculate(IEnumerable<FuelEntry> entries)
    {
        var all = entries.ToList();
        var byTank = all.GroupBy(e => e.TankNumber <= 0 ? 1 : e.TankNumber);

        foreach (var tankGroup in byTank)
        {
            var ordered = tankGroup
                .OrderBy(e => e.OccurredAtUtc)
                .ThenBy(e => e.OdometerKm)
                .ThenBy(e => e.CreatedAtUtc)
                .ThenBy(e => e.Id, StringComparer.Ordinal)
                .ToList();

            double? prevOdo = null;
            double? lastFullOdo = null;
            double pendingPartialVolume = 0;
            double pendingPartialCost = 0;

            foreach (var entry in ordered)
            {
                entry.ComputedDistanceKm = null;
                entry.ComputedSpanDistanceKm = null;
                entry.ComputedSpanVolumeLiters = null;
                entry.ComputedSpanCost = null;
                entry.ComputedKmPerLiter = null;
                entry.ComputedCostPerKm = null;
                entry.IsEfficiencyPending = false;
                entry.IsChainBreak = false;

                if (prevOdo.HasValue)
                {
                    var step = entry.OdometerKm - prevOdo.Value;
                    if (step >= 0 && !entry.IsMissedFill)
                    {
                        entry.ComputedDistanceKm = step;
                    }
                }

                if (entry.IsMissedFill)
                {
                    // Reset efficiency chain so we never report bogus spikes across missing logs.
                    entry.IsChainBreak = true;
                    pendingPartialVolume = 0;
                    pendingPartialCost = 0;
                    if (entry.IsFullTank)
                    {
                        lastFullOdo = entry.OdometerKm;
                        entry.IsEfficiencyPending = false;
                    }
                    else
                    {
                        lastFullOdo = null;
                        entry.IsEfficiencyPending = true;
                    }

                    prevOdo = entry.OdometerKm;
                    continue;
                }

                if (!entry.IsFullTank)
                {
                    if (lastFullOdo.HasValue)
                    {
                        pendingPartialVolume += entry.VolumeLiters;
                        pendingPartialCost += entry.TotalCost;
                    }
                    entry.IsEfficiencyPending = true;
                    prevOdo = entry.OdometerKm;
                    continue;
                }

                // Full tank entry (not marked missed)
                if (!lastFullOdo.HasValue)
                {
                    // First full tank establishes the baseline odometer.
                    pendingPartialVolume = 0;
                    pendingPartialCost = 0;
                    lastFullOdo = entry.OdometerKm;
                    entry.IsEfficiencyPending = false;
                    prevOdo = entry.OdometerKm;
                    continue;
                }

                var spanDist = entry.OdometerKm - lastFullOdo.Value;
                var spanVol = entry.VolumeLiters + pendingPartialVolume;
                var spanCost = entry.TotalCost + pendingPartialCost;

                if (spanDist > 0 && spanVol > 0)
                {
                    entry.ComputedSpanDistanceKm = spanDist;
                    entry.ComputedSpanVolumeLiters = spanVol;
                    entry.ComputedSpanCost = spanCost;
                    entry.ComputedKmPerLiter = spanDist / spanVol;
                    entry.ComputedCostPerKm = spanCost / spanDist;
                }

                pendingPartialVolume = 0;
                pendingPartialCost = 0;
                lastFullOdo = entry.OdometerKm;
                prevOdo = entry.OdometerKm;
            }
        }

        return all
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.OdometerKm)
            .ThenByDescending(e => e.CreatedAtUtc)
            .ToList();
    }

    public static FuelEntryPreview PreviewEntry(
        IEnumerable<FuelEntry> existingEntries,
        FuelEntry candidate,
        double? tankCapacityLiters = null)
    {
        var warnings = new List<string>();
        var tank = candidate.TankNumber <= 0 ? 1 : candidate.TankNumber;

        var clones = existingEntries
            .Where(e => e.Id != candidate.Id && (e.TankNumber <= 0 ? 1 : e.TankNumber) == tank)
            .Select(CloneBasic)
            .ToList();

        var prev = clones
            .Where(e => e.OccurredAtUtc < candidate.OccurredAtUtc)
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.OdometerKm)
            .FirstOrDefault();

        var sameTime = clones
            .Where(e => e.OccurredAtUtc == candidate.OccurredAtUtc && e.OdometerKm != candidate.OdometerKm)
            .OrderByDescending(e => e.OdometerKm)
            .FirstOrDefault();

        var next = clones
            .Where(e => e.OccurredAtUtc > candidate.OccurredAtUtc)
            .OrderBy(e => e.OccurredAtUtc)
            .ThenBy(e => e.OdometerKm)
            .FirstOrDefault();

        if (prev != null && candidate.OdometerKm < prev.OdometerKm)
        {
            warnings.Add($"Odometer is lower than the previous entry ({prev.OdometerKm:0.#} km).");
        }
        else if (sameTime != null && candidate.OdometerKm < sameTime.OdometerKm)
        {
            warnings.Add($"Odometer is lower than another entry at the same time ({sameTime.OdometerKm:0.#} km).");
        }
        if (next != null && candidate.OdometerKm > next.OdometerKm)
        {
            warnings.Add($"Odometer is higher than the next entry ({next.OdometerKm:0.#} km).");
        }
        if (tankCapacityLiters is > 0 && candidate.VolumeLiters > tankCapacityLiters.Value * 1.15)
        {
            warnings.Add($"Volume exceeds tank capacity ({tankCapacityLiters.Value:0.#} L) by >15%.");
        }

        var candidateClone = CloneBasic(candidate);
        clones.Add(candidateClone);
        Recalculate(clones);

        string note;
        if (clones.Count == 1)
        {
            note = candidate.IsFullTank
                ? "Baseline full tank saved. Efficiency starts on your next full fill."
                : "First entry (partial). Log a full tank to establish a baseline.";
        }
        else if (candidateClone.IsChainBreak)
        {
            note = candidate.IsFullTank
                ? "Chain reset due to missed fill. Next full fill will calculate efficiency."
                : "Chain reset (partial). Next full fill starts a fresh baseline.";
        }
        else if (candidateClone.IsEfficiencyPending)
        {
            note = "Partial fill saved. Efficiency will calculate on the next full tank.";
        }
        else if (candidateClone.ComputedKmPerLiter.HasValue)
        {
            note = "Ready — efficiency calculated from previous full tank.";
        }
        else
        {
            note = "Baseline recorded. Next full fill will compute efficiency.";
        }

        return new FuelEntryPreview
        {
            StepDistanceKm = candidateClone.ComputedDistanceKm,
            SpanDistanceKm = candidateClone.ComputedSpanDistanceKm,
            SpanVolumeLiters = candidateClone.ComputedSpanVolumeLiters,
            EstimatedKmPerLiter = candidateClone.ComputedKmPerLiter,
            EstimatedCostPerKm = candidateClone.ComputedCostPerKm,
            StatusNote = note,
            Warnings = warnings
        };
    }

    public static (double? Volume, double? UnitPrice, double? TotalCost) CalculateTwoOfThree(
        double? volume,
        double? unitPrice,
        double? totalCost,
        string lastEditedField)
    {
        var hasVol = volume is > 0;
        var hasPrice = unitPrice is > 0;
        var hasTotal = totalCost is > 0;

        if (lastEditedField == "volume")
        {
            if (hasVol && hasPrice) return (volume, unitPrice, Math.Round(volume!.Value * unitPrice!.Value, 2));
            if (hasVol && hasTotal) return (volume, Math.Round(totalCost!.Value / volume!.Value, 3), totalCost);
        }
        else if (lastEditedField == "price")
        {
            if (hasPrice && hasVol) return (volume, unitPrice, Math.Round(volume!.Value * unitPrice!.Value, 2));
            if (hasPrice && hasTotal) return (Math.Round(totalCost!.Value / unitPrice!.Value, 3), unitPrice, totalCost);
        }
        else if (lastEditedField == "total")
        {
            if (hasTotal && hasPrice) return (Math.Round(totalCost!.Value / unitPrice!.Value, 3), unitPrice, totalCost);
            if (hasTotal && hasVol) return (volume, Math.Round(totalCost!.Value / volume!.Value, 3), totalCost);
        }

        return (volume, unitPrice, totalCost);
    }

    private static FuelEntry CloneBasic(FuelEntry e) => new()
    {
        Id = e.Id,
        VehicleId = e.VehicleId,
        TankNumber = e.TankNumber,
        OccurredAtUtc = e.OccurredAtUtc,
        OdometerKm = e.OdometerKm,
        VolumeLiters = e.VolumeLiters,
        PricePerLiter = e.PricePerLiter,
        TotalCost = e.TotalCost,
        IsFullTank = e.IsFullTank,
        IsMissedFill = e.IsMissedFill,
        CreatedAtUtc = e.CreatedAtUtc
    };
}
