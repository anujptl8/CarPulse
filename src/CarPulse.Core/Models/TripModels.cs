namespace CarPulse.Core.Models;

public sealed class TripPoint
{
    public DateTime TimestampUtc { get; set; }
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double SpeedKmh { get; set; }
    public double? AltitudeM { get; set; }
    public double? AccuracyM { get; set; }
    public double? BearingDeg { get; set; }
}

public sealed class TripStop
{
    public double Lat { get; set; }
    public double Lon { get; set; }
    public DateTime ArrivedAtUtc { get; set; }
    public DateTime DepartedAtUtc { get; set; }
    public double DurationMinutes { get; set; }
    public string Label { get; set; } = string.Empty;
    public bool IsGapStop { get; set; }
}

public enum TripEventKind
{
    HardBrake = 0,
    HardAccel = 1
}

public sealed class TripEvent
{
    public DateTime TimestampUtc { get; set; }
    public double Lat { get; set; }
    public double Lon { get; set; }
    public TripEventKind Kind { get; set; }
    public double MagnitudeG { get; set; }
    public double SpeedKmh { get; set; }
    public int PointIndex { get; set; }
}

public sealed class TripSpeedBand
{
    public string Label { get; set; } = string.Empty;
    public double MinKmh { get; set; }
    public double? MaxKmh { get; set; }
    public double Seconds { get; set; }
    public double DistanceKm { get; set; }
    public double SharePct { get; set; }
}

public sealed class TripSummaryMetrics
{
    public double DistanceKm { get; set; }
    public double TotalSeconds { get; set; }
    public double MovingSeconds { get; set; }
    public double IdleSeconds { get; set; }
    public double ParkedOffSeconds { get; set; }
    public double AvgSpeedKmh { get; set; }
    public double MovingAvgSpeedKmh { get; set; }
    public double CruisingSpeedKmh { get; set; }
    public double MaxSpeedKmh { get; set; }
    public double ElevationGainM { get; set; }
    public double ElevationLossM { get; set; }
    public int FluidityScore { get; set; }
    public List<TripStop> Stops { get; set; } = [];
    public List<TripEvent> Events { get; set; } = [];
    public List<TripSpeedBand> SpeedBands { get; set; } = [];
}

public sealed class PrivacyZone
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Home";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double RadiusMeters { get; set; } = 300;
}

public sealed class SavedPlace
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double RadiusMeters { get; set; } = 150;
}

public sealed class ParkedLocation
{
    public string VehicleId { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lon { get; set; }
    public DateTime ParkedAtUtc { get; set; } = DateTime.UtcNow;
    public string TripId { get; set; } = string.Empty;
    public string PlaceLabel { get; set; } = string.Empty;
}

public sealed class TripTrackBackup
{
    public string TripId { get; set; } = string.Empty;
    public List<TripPoint> Points { get; set; } = [];
}

public sealed class TripCalendarDay
{
    public DateTime DateLocal { get; set; }
    public int TripCount { get; set; }
    public double DistanceKm { get; set; }
}

public sealed class TripPeriodInsights
{
    public int TripCount { get; set; }
    public double TotalDistanceKm { get; set; }
    public double TotalMovingSeconds { get; set; }
    public double TotalIdleSeconds { get; set; }
    public double TotalParkedOffSeconds { get; set; }
    public double AvgTripDistanceKm { get; set; }
    public double WeightedAvgSpeedKmh { get; set; }
    public double TopSpeedKmh { get; set; }
    public double AvgCruisingSpeedKmh { get; set; }
    public int TotalHardBrakes { get; set; }
    public int TotalHardAccels { get; set; }
    public double AvgFluidityScore { get; set; }
    public TripEntry? LongestTrip { get; set; }
    public TripEntry? FastestCruiseTrip { get; set; }
    public DateTime? BusiestDay { get; set; }
    public double BusiestDayKm { get; set; }
    public List<TripSpeedBand> SpeedBands { get; set; } = [];
    public List<TripCalendarDay> CalendarDays { get; set; } = [];
    public double[] HourlyCounts { get; set; } = new double[24];
}
