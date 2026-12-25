namespace CarPulse.Core.Models;

public sealed class ExpenseEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public ExpenseGroup Group { get; set; } = ExpenseGroup.Service;
    public string Title { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public double? OdometerKm { get; set; }
    public double? PartsCost { get; set; }
    public double? LaborCost { get; set; }
    public double TotalCost { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public string PartBrand { get; set; } = string.Empty;
    public string PartNumber { get; set; } = string.Empty;
    public DateTime? WarrantyExpiryUtc { get; set; }
    public double? WarrantyExpiryKm { get; set; }
    public string ReceiptPhotoPath { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
