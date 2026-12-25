namespace CarPulse.Core.Models;

public sealed class TripEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "Personal"; // Personal, Business, Commute, Road Trip
    public string StartPlace { get; set; } = string.Empty;
    public string EndPlace { get; set; } = string.Empty;
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAtUtc { get; set; }
    public double? StartOdometerKm { get; set; }
    public double? EndOdometerKm { get; set; }
    public double DistanceKm { get; set; }
    public double? EstimatedFuelCost { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
