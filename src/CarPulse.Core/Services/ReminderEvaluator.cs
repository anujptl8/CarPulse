using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed class EvaluatedReminder
{
    public Reminder Reminder { get; init; } = new();
    public ReminderStatus Status { get; init; }
    public double? RemainingKm { get; init; }
    public int? RemainingDays { get; init; }
    public string StatusText { get; init; } = string.Empty;
}

public static class ReminderEvaluator
{
    public const double DueSoonKmThreshold = 500.0;
    public const int DueSoonDaysThreshold = 14;

    public static List<EvaluatedReminder> EvaluateAll(
        IEnumerable<Reminder> reminders,
        double currentOdometerKm,
        DateTime nowUtc,
        DistanceUnit distanceUnit = DistanceUnit.Kilometers,
        double dueSoonKmThreshold = DueSoonKmThreshold,
        int dueSoonDaysThreshold = DueSoonDaysThreshold)
    {
        return reminders
            .Where(r => r.IsEnabled)
            .Select(r => Evaluate(r, currentOdometerKm, nowUtc, distanceUnit, dueSoonKmThreshold, dueSoonDaysThreshold))
            .OrderByDescending(r => r.Status)
            .ThenBy(r => r.RemainingDays ?? int.MaxValue)
            .ThenBy(r => r.RemainingKm ?? double.MaxValue)
            .ToList();
    }

    public static EvaluatedReminder Evaluate(
        Reminder reminder,
        double currentOdometerKm,
        DateTime nowUtc,
        DistanceUnit distanceUnit = DistanceUnit.Kilometers,
        double dueSoonKmThreshold = DueSoonKmThreshold,
        int dueSoonDaysThreshold = DueSoonDaysThreshold)
    {
        double? remainingKm = reminder.NextDueOdometerKm.HasValue
            ? reminder.NextDueOdometerKm.Value - currentOdometerKm
            : null;

        int? remainingDays = reminder.NextDueDateUtc.HasValue
            ? (reminder.NextDueDateUtc.Value.ToLocalTime().Date - nowUtc.ToLocalTime().Date).Days
            : null;

        var status = ReminderStatus.Ok;
        if ((remainingKm.HasValue && remainingKm.Value < 0) || (remainingDays.HasValue && remainingDays.Value < 0))
            status = ReminderStatus.Overdue;
        else if ((remainingKm.HasValue && remainingKm.Value <= dueSoonKmThreshold) ||
                 (remainingDays.HasValue && remainingDays.Value <= dueSoonDaysThreshold))
            status = ReminderStatus.DueSoon;

        var parts = new List<string>();
        var distLabel = UnitConverter.DistanceLabel(distanceUnit);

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

        var text = parts.Count == 0
            ? "No target set"
            : char.ToUpperInvariant(parts[0][0]) + parts[0][1..] + (parts.Count > 1 ? $" · {parts[1]}" : string.Empty);

        return new EvaluatedReminder
        {
            Reminder = reminder,
            Status = status,
            RemainingKm = remainingKm,
            RemainingDays = remainingDays,
            StatusText = text
        };
    }

    public static void MarkCompleted(Reminder reminder, double completedOdometerKm, DateTime completedAtUtc)
    {
        reminder.LastCompletedOdometerKm = completedOdometerKm;
        reminder.LastCompletedDateUtc = completedAtUtc;

        if (!reminder.IsRecurring)
        {
            reminder.IsEnabled = false;
            return;
        }

        if (reminder.IntervalKm is > 0)
            reminder.NextDueOdometerKm = completedOdometerKm + reminder.IntervalKm.Value;

        if (reminder.IntervalMonths is > 0)
            reminder.NextDueDateUtc = completedAtUtc.AddMonths(reminder.IntervalMonths.Value);
    }
}
