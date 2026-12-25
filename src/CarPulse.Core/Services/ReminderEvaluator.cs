using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed class EvaluatedReminder
{
    public Reminder Reminder { get; init; } = new();
    public ReminderStatus Status { get; init; }
    public double? RemainingKm { get; init; }
    public int? RemainingDays { get; init; }
    public double? DistanceProgress { get; init; }
    public double? TimeProgress { get; init; }
    public double EffectiveProgress { get; init; }
    public DateTime? EstimatedDueDateUtc { get; init; }
    public DateTime? EffectiveDueDateUtc { get; init; }
    public string WinningTrigger { get; init; } = string.Empty;
    public bool IsPaused { get; init; }
    public bool IsCompleted { get; init; }
    public string StatusText { get; init; } = string.Empty;
    public string PredictionText { get; init; } = string.Empty;
}

public static class ReminderEvaluator
{
    public const double DueSoonKmThreshold = 500.0;
    public const int DueSoonDaysThreshold = 14;

    /// <summary>
    /// Computes average daily distance (km/day) from odometer logs.
    /// Prefers the last 90 days when at least 3 samples span >= 7 days; otherwise falls back to full history.
    /// </summary>
    public static double? ComputeAverageDailyKm(
        IEnumerable<FuelEntry> fuelEntries,
        IEnumerable<ExpenseEntry>? expenses = null,
        IEnumerable<TripEntry>? trips = null,
        DateTime? nowUtc = null)
    {
        var samples = new List<(DateTime DateUtc, double OdoKm)>();
        foreach (var f in fuelEntries)
            if (f.OdometerKm > 0) samples.Add((f.OccurredAtUtc, f.OdometerKm));
        if (expenses != null)
            foreach (var e in expenses)
                if (e.OdometerKm is > 0) samples.Add((e.OccurredAtUtc, e.OdometerKm.Value));
        if (trips != null)
            foreach (var t in trips)
                if (t.EndOdometerKm is > 0) samples.Add(((t.EndedAtUtc ?? t.StartedAtUtc), t.EndOdometerKm.Value));

        if (samples.Count < 2) return null;
        samples.Sort((a, b) => a.DateUtc.CompareTo(b.DateUtc));

        var refNow = nowUtc ?? samples[^1].DateUtc;
        var recentCutoff = refNow.AddDays(-90);
        var recent = samples.Where(s => s.DateUtc >= recentCutoff).ToList();

        double? rate = TryRate(recent, minSamples: 3, minDays: 7);
        if (rate.HasValue) return rate;

        return TryRate(samples, minSamples: 2, minDays: 7);
    }

    private static double? TryRate(List<(DateTime DateUtc, double OdoKm)> sorted, int minSamples, double minDays)
    {
        if (sorted.Count < minSamples) return null;
        var first = sorted[0];
        var last = sorted[^1];
        var days = (last.DateUtc - first.DateUtc).TotalDays;
        var dist = last.OdoKm - first.OdoKm;
        if (days < minDays || dist <= 0) return null;
        var rate = dist / days;
        return rate is > 0 and < 2000 ? rate : null;
    }

    public static List<EvaluatedReminder> EvaluateAll(
        IEnumerable<Reminder> reminders,
        double currentOdometerKm,
        DateTime nowUtc,
        DistanceUnit distanceUnit = DistanceUnit.Kilometers,
        double dueSoonKmThreshold = DueSoonKmThreshold,
        int dueSoonDaysThreshold = DueSoonDaysThreshold,
        double? avgDailyKm = null)
    {
        return reminders
            .Where(r => r.IsEnabled && !r.IsCompleted)
            .Select(r => Evaluate(r, currentOdometerKm, nowUtc, distanceUnit, dueSoonKmThreshold, dueSoonDaysThreshold, avgDailyKm))
            .OrderByDescending(r => r.Status)
            .ThenByDescending(r => r.EffectiveProgress)
            .ThenBy(r => r.EffectiveDueDateUtc ?? DateTime.MaxValue)
            .ThenBy(r => r.RemainingDays ?? int.MaxValue)
            .ThenBy(r => r.RemainingKm ?? double.MaxValue)
            .ToList();
    }

    public static List<EvaluatedReminder> EvaluateAllIncludingInactive(
        IEnumerable<Reminder> reminders,
        double currentOdometerKm,
        DateTime nowUtc,
        DistanceUnit distanceUnit = DistanceUnit.Kilometers,
        double dueSoonKmThreshold = DueSoonKmThreshold,
        int dueSoonDaysThreshold = DueSoonDaysThreshold,
        double? avgDailyKm = null)
    {
        return reminders
            .Select(r => Evaluate(r, currentOdometerKm, nowUtc, distanceUnit, dueSoonKmThreshold, dueSoonDaysThreshold, avgDailyKm))
            .OrderBy(r => r.IsCompleted ? 2 : r.IsPaused ? 1 : 0)
            .ThenByDescending(r => r.Status)
            .ThenByDescending(r => r.EffectiveProgress)
            .ThenBy(r => r.EffectiveDueDateUtc ?? DateTime.MaxValue)
            .ToList();
    }

    public static EvaluatedReminder Evaluate(
        Reminder reminder,
        double currentOdometerKm,
        DateTime nowUtc,
        DistanceUnit distanceUnit = DistanceUnit.Kilometers,
        double dueSoonKmThreshold = DueSoonKmThreshold,
        int dueSoonDaysThreshold = DueSoonDaysThreshold,
        double? avgDailyKm = null)
    {
        var isPaused = !reminder.IsEnabled && !reminder.IsCompleted;
        var kmLead = reminder.AlertLeadKm is > 0 ? reminder.AlertLeadKm.Value : dueSoonKmThreshold;
        var dayLead = reminder.AlertLeadDays is > 0 ? reminder.AlertLeadDays.Value : dueSoonDaysThreshold;

        double? remainingKm = reminder.NextDueOdometerKm.HasValue
            ? reminder.NextDueOdometerKm.Value - currentOdometerKm
            : null;

        int? remainingDays = reminder.NextDueDateUtc.HasValue
            ? (reminder.NextDueDateUtc.Value.ToLocalTime().Date - nowUtc.ToLocalTime().Date).Days
            : null;

        // Compute life-consumed progress (0 = just serviced, 1 = due now, >1 = overdue)
        double? distProgress = null;
        if (reminder.NextDueOdometerKm.HasValue)
        {
            var baseOdo = reminder.LastCompletedOdometerKm
                          ?? (reminder.IntervalKm is > 0 ? reminder.NextDueOdometerKm.Value - reminder.IntervalKm.Value : (double?)null);
            if (baseOdo.HasValue && reminder.NextDueOdometerKm.Value > baseOdo.Value)
            {
                distProgress = Math.Max(0, (currentOdometerKm - baseOdo.Value) / (reminder.NextDueOdometerKm.Value - baseOdo.Value));
            }
            else if (remainingKm.HasValue && remainingKm.Value < 0)
            {
                distProgress = 1.1;
            }
        }

        double? timeProgress = null;
        if (reminder.NextDueDateUtc.HasValue)
        {
            var baseDate = reminder.LastCompletedDateUtc
                           ?? (reminder.IntervalMonths is > 0 ? reminder.NextDueDateUtc.Value.AddMonths(-reminder.IntervalMonths.Value) : (DateTime?)null);
            if (baseDate.HasValue && reminder.NextDueDateUtc.Value > baseDate.Value)
            {
                var totalDays = (reminder.NextDueDateUtc.Value - baseDate.Value).TotalDays;
                var elapsedDays = (nowUtc - baseDate.Value).TotalDays;
                if (totalDays > 0) timeProgress = Math.Max(0, elapsedDays / totalDays);
            }
            else if (remainingDays.HasValue && remainingDays.Value < 0)
            {
                timeProgress = 1.1;
            }
        }

        var effProgress = Math.Max(distProgress ?? 0, timeProgress ?? 0);

        // Predict due date for distance trigger using actual driving pace
        DateTime? estKmDueUtc = null;
        if (remainingKm.HasValue && avgDailyKm is > 0)
        {
            var daysToKmTarget = remainingKm.Value / avgDailyKm.Value;
            var clampedDays = Math.Clamp(daysToKmTarget, -3650, 3650);
            estKmDueUtc = nowUtc.Date.AddDays(clampedDays);
        }

        DateTime? effectiveDueUtc = null;
        string winningTrigger = string.Empty;
        if (estKmDueUtc.HasValue && reminder.NextDueDateUtc.HasValue)
        {
            if (estKmDueUtc.Value <= reminder.NextDueDateUtc.Value)
            {
                effectiveDueUtc = estKmDueUtc.Value;
                winningTrigger = "Distance";
            }
            else
            {
                effectiveDueUtc = reminder.NextDueDateUtc.Value;
                winningTrigger = "Time";
            }
        }
        else if (estKmDueUtc.HasValue)
        {
            effectiveDueUtc = estKmDueUtc.Value;
            winningTrigger = "Distance";
        }
        else if (reminder.NextDueDateUtc.HasValue)
        {
            effectiveDueUtc = reminder.NextDueDateUtc.Value;
            winningTrigger = "Time";
        }
        else if (reminder.NextDueOdometerKm.HasValue)
        {
            winningTrigger = "Distance";
        }

        var status = ReminderStatus.Ok;
        if (!reminder.IsCompleted && !isPaused)
        {
            if ((remainingKm.HasValue && remainingKm.Value < 0) || (remainingDays.HasValue && remainingDays.Value < 0))
            {
                status = ReminderStatus.Overdue;
                if (remainingKm is < 0 && remainingDays is < 0)
                    winningTrigger = "Both overdue";
                else if (remainingKm is < 0)
                    winningTrigger = "Distance";
                else if (remainingDays is < 0)
                    winningTrigger = "Time";
            }
            else if ((remainingKm.HasValue && remainingKm.Value <= kmLead) ||
                     (remainingDays.HasValue && remainingDays.Value <= dayLead))
            {
                status = ReminderStatus.DueSoon;
            }
        }

        var parts = new List<string>();
        var distLabel = UnitConverter.DistanceLabel(distanceUnit);

        if (reminder.IsCompleted)
        {
            parts.Add("completed");
        }
        else if (isPaused)
        {
            parts.Add("paused");
        }
        else
        {
            if (remainingKm.HasValue)
            {
                var disp = UnitConverter.FromKm(Math.Abs(remainingKm.Value), distanceUnit);
                parts.Add(remainingKm.Value < 0
                    ? $"overdue by {disp:0} {distLabel}"
                    : $"in {disp:0} {distLabel}");
            }

            if (remainingDays.HasValue)
            {
                parts.Add(remainingDays.Value < 0
                    ? $"overdue by {Math.Abs(remainingDays.Value)} d"
                    : remainingDays.Value == 0
                        ? "today"
                        : $"in {remainingDays.Value} d");
            }
        }

        var text = parts.Count == 0
            ? "No target set"
            : char.ToUpperInvariant(parts[0][0]) + parts[0][1..] + (parts.Count > 1 ? $" · {parts[1]}" : string.Empty);

        var predictionText = string.Empty;
        if (!reminder.IsCompleted && !isPaused && effectiveDueUtc.HasValue)
        {
            var localDue = effectiveDueUtc.Value.ToLocalTime();
            if (status == ReminderStatus.Overdue)
            {
                predictionText = $"Action needed ({winningTrigger})";
            }
            else if (winningTrigger == "Distance" && estKmDueUtc.HasValue)
            {
                var estDays = Math.Max(0, (localDue.Date - nowUtc.ToLocalTime().Date).Days);
                predictionText = reminder.NextDueDateUtc.HasValue
                    ? $"Est. ~{localDue:dd MMM yyyy} ({estDays}d) · Distance comes first"
                    : $"Est. ~{localDue:dd MMM yyyy} ({estDays}d) at current pace";
            }
            else if (winningTrigger == "Time" && reminder.NextDueDateUtc.HasValue)
            {
                predictionText = reminder.NextDueOdometerKm.HasValue
                    ? $"Due {localDue:dd MMM yyyy} · Time comes first"
                    : $"Due {localDue:dd MMM yyyy}";
            }
        }

        return new EvaluatedReminder
        {
            Reminder = reminder,
            Status = status,
            RemainingKm = remainingKm,
            RemainingDays = remainingDays,
            DistanceProgress = distProgress,
            TimeProgress = timeProgress,
            EffectiveProgress = effProgress,
            EstimatedDueDateUtc = estKmDueUtc,
            EffectiveDueDateUtc = effectiveDueUtc,
            WinningTrigger = winningTrigger,
            IsPaused = isPaused,
            IsCompleted = reminder.IsCompleted,
            StatusText = text,
            PredictionText = predictionText
        };
    }

    public static void ApplyLastServiceAnchor(Reminder reminder, double? lastOdometerKm, DateTime? lastDateUtc)
    {
        reminder.LastCompletedOdometerKm = lastOdometerKm;
        reminder.LastCompletedDateUtc = lastDateUtc;

        if (reminder.IntervalKm is > 0 && lastOdometerKm.HasValue)
            reminder.NextDueOdometerKm = lastOdometerKm.Value + reminder.IntervalKm.Value;

        if (reminder.IntervalMonths is > 0 && lastDateUtc.HasValue)
            reminder.NextDueDateUtc = lastDateUtc.Value.AddMonths(reminder.IntervalMonths.Value);
    }

    public static void Snooze(Reminder reminder, double extraKm, int extraDays, double currentOdometerKm, DateTime nowUtc)
    {
        if (extraKm > 0 && reminder.NextDueOdometerKm.HasValue)
        {
            var anchor = Math.Max(currentOdometerKm, reminder.NextDueOdometerKm.Value);
            reminder.NextDueOdometerKm = anchor + extraKm;
        }
        if (extraDays > 0 && reminder.NextDueDateUtc.HasValue)
        {
            var anchor = reminder.NextDueDateUtc.Value > nowUtc ? reminder.NextDueDateUtc.Value : nowUtc;
            reminder.NextDueDateUtc = anchor.AddDays(extraDays);
        }
        if (!reminder.NextDueOdometerKm.HasValue && extraKm > 0)
            reminder.NextDueOdometerKm = currentOdometerKm + extraKm;
        if (!reminder.NextDueDateUtc.HasValue && extraDays > 0)
            reminder.NextDueDateUtc = nowUtc.AddDays(extraDays);

        reminder.SnoozeCount++;
    }

    public static void MarkCompleted(Reminder reminder, double completedOdometerKm, DateTime completedAtUtc)
    {
        reminder.LastCompletedOdometerKm = completedOdometerKm;
        reminder.LastCompletedDateUtc = completedAtUtc;
        reminder.SnoozeCount = 0;

        if (!reminder.IsRecurring)
        {
            reminder.IsEnabled = false;
            reminder.IsCompleted = true;
            return;
        }

        reminder.IsCompleted = false;
        reminder.IsEnabled = true;

        if (reminder.IntervalKm is > 0)
            reminder.NextDueOdometerKm = completedOdometerKm + reminder.IntervalKm.Value;

        if (reminder.IntervalMonths is > 0)
            reminder.NextDueDateUtc = completedAtUtc.AddMonths(reminder.IntervalMonths.Value);
    }
}
