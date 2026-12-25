namespace CarPulse.Core.Models;

public sealed class VehicleDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string DocType { get; set; } = "RC"; // RC, Insurance, PUC, Driving License, Invoice, Warranty, Other
    public string Title { get; set; } = string.Empty;
    public string DocumentNumber { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public DateTime? ExpiryDateUtc { get; set; }
    public string LocalFilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class VehicleSpecs
{
    public string VehicleId { get; set; } = string.Empty;
    public string EngineOilGrade { get; set; } = string.Empty;
    public string OilCapacity { get; set; } = string.Empty;
    public string CoolantSpec { get; set; } = string.Empty;
    public string BrakeFluidSpec { get; set; } = string.Empty;
    public string GearboxOilSpec { get; set; } = string.Empty;
    public string BatterySpec { get; set; } = string.Empty;
    public string TyreSize { get; set; } = string.Empty;
    public double? RecommendedFrontPsi { get; set; }
    public double? RecommendedRearPsi { get; set; }
    public double? RecommendedSparePsi { get; set; }
    public string WiperSizes { get; set; } = string.Empty;
    public string BulbTypes { get; set; } = string.Empty;
    public string ServiceAdvisorName { get; set; } = string.Empty;
    public string ServiceAdvisorPhone { get; set; } = string.Empty;
    public string RoadsideAssistancePhone { get; set; } = string.Empty;
    public string InsurancePolicyNumber { get; set; } = string.Empty;
    public string InsuranceHelpline { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class TyreLog
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public double? OdometerKm { get; set; }
    public string ActionType { get; set; } = "Pressure Check"; // Pressure Check, Rotation, Alignment & Balancing, New Tyres, Puncture Repair
    public double? FrontLeftPsi { get; set; }
    public double? FrontRightPsi { get; set; }
    public double? RearLeftPsi { get; set; }
    public double? RearRightPsi { get; set; }
    public double? SparePsi { get; set; }
    public double? FrontLeftTreadMm { get; set; }
    public double? FrontRightTreadMm { get; set; }
    public double? RearLeftTreadMm { get; set; }
    public double? RearRightTreadMm { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
