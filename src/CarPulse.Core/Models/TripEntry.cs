using System.Text.Json.Serialization;

namespace CarPulse.Core.Models;

public sealed class TripEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string Category { get; set; } = "Personal"; // Personal, Business, Commute, Road Trip
    public string StartPlace { get; set; } = string.Empty;
    public string EndPlace { get; set; } = string.Empty;

    [JsonIgnore]
    public string Title
    {
        get
        {
            var s = ShortLabel(StartPlace);
            var e = ShortLabel(EndPlace);
            // If both share the same short village (e.g. "Sapane, Wada"), show the fuller label instead of "Sapane → Sapane".
            if (!string.IsNullOrWhiteSpace(s) && string.Equals(s, e, StringComparison.OrdinalIgnoreCase))
            {
                var sFull = StartPlace.Trim();
                var eFull = EndPlace.Trim();
                if (!string.Equals(sFull, eFull, StringComparison.OrdinalIgnoreCase))
                    return $"{sFull} → {eFull}";
                if (sFull.Contains(','))
                    return $"{sFull} → {eFull}";
            }
            if (!string.IsNullOrWhiteSpace(s) && !string.IsNullOrWhiteSpace(e))
                return $"{s} → {e}";
            if (!string.IsNullOrWhiteSpace(s)) return s;
            if (!string.IsNullOrWhiteSpace(e)) return e;
            return $"Drive · {StartedAtUtc.ToLocalTime():dd MMM HH:mm}";
        }
    }

    private static string ShortLabel(string? place) =>
        string.IsNullOrWhiteSpace(place) ? string.Empty : place.Split(',')[0].Trim();
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAtUtc { get; set; }
    public double? StartOdometerKm { get; set; }
    public double? EndOdometerKm { get; set; }
    public double DistanceKm { get; set; }
    public double? EstimatedFuelCost { get; set; }
    public bool IsPassenger { get; set; }
    public string Tags { get; set; } = string.Empty;
    public double TotalSeconds { get; set; }
    public double MovingSeconds { get; set; }
    public double IdleSeconds { get; set; }
    public double ParkedOffSeconds { get; set; }
    public double AvgSpeedKmh { get; set; }
    public double CruisingSpeedKmh { get; set; }
    public double MaxSpeedKmh { get; set; }
    public double ElevationGainM { get; set; }
    public double ElevationLossM { get; set; }
    public int HardBrakes { get; set; }
    public int HardAccels { get; set; }
    public int StopCount { get; set; }
    public int LegCount { get; set; } = 1;
    public double LastLegDistanceKm { get; set; }
    public int FluidityScore { get; set; }
    public double? StartLat { get; set; }
    public double? StartLon { get; set; }
    public double? EndLat { get; set; }
    public double? EndLon { get; set; }
    public bool RecordedViaGps { get; set; }
    public string Source { get; set; } = "Manual"; // Manual, AutoBT, GPX
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
