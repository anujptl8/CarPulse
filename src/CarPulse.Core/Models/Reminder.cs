namespace CarPulse.Core.Models;

public sealed class Reminder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public double? IntervalKm { get; set; }
    public int? IntervalMonths { get; set; }
    public double? NextDueOdometerKm { get; set; }
    public DateTime? NextDueDateUtc { get; set; }
    public double? LastCompletedOdometerKm { get; set; }
    public DateTime? LastCompletedDateUtc { get; set; }
    public bool IsRecurring { get; set; } = true;
    public bool IsEnabled { get; set; } = true;
    public bool IsCompleted { get; set; }
    public int SnoozeCount { get; set; }
    public double? EstimatedCost { get; set; }
    public double? AlertLeadKm { get; set; }
    public int? AlertLeadDays { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
