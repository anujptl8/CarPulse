namespace CarPulse.Core.Models;

public sealed class FuelEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public int TankNumber { get; set; } = 1;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public double OdometerKm { get; set; }
    public double VolumeLiters { get; set; }
    public double PricePerLiter { get; set; }
    public double TotalCost { get; set; }
    public bool IsFullTank { get; set; } = true;
    public bool IsMissedFill { get; set; }
    public string FuelGrade { get; set; } = string.Empty;
    public string StationName { get; set; } = string.Empty;
    public string DrivingTags { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string ReceiptPhotoPath { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;

    // Deterministic derived values populated by FuelEfficiencyCalculator
    public double? ComputedDistanceKm { get; set; }
    public double? ComputedSpanDistanceKm { get; set; }
    public double? ComputedSpanVolumeLiters { get; set; }
    public double? ComputedSpanCost { get; set; }
    public double? ComputedKmPerLiter { get; set; }
    public double? ComputedCostPerKm { get; set; }
    public bool IsEfficiencyPending { get; set; }
    public bool IsChainBreak { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
