using CarPulse.Core.Models;

namespace CarPulse.App.Services;

public sealed record LiveTripSnapshot(
    bool IsRecording,
    string VehicleId,
    string VehicleName,
    string Source,
    DateTime StartedAtUtc,
    double DistanceKm,
    double SpeedKmh,
    double AccuracyM,
    IReadOnlyList<TripPoint> Points);

public sealed class TripRecorderManager
{
    public event Action<LiveTripSnapshot>? StateChanged;

    public LiveTripSnapshot Current { get; private set; } = new(false, string.Empty, string.Empty, "Manual", DateTime.UtcNow, 0, 0, 0, []);

    public void Publish(LiveTripSnapshot snapshot)
    {
        Current = snapshot;
        StateChanged?.Invoke(snapshot);
    }

    public void MarkStopped()
    {
        Current = new(false, string.Empty, string.Empty, "Manual", DateTime.UtcNow, 0, 0, 0, []);
        StateChanged?.Invoke(Current);
    }

    public void StartRecording(string vehicleId, string vehicleName, string source = "Manual", int standstillMinutes = 15)
    {
#if ANDROID
        Platforms.Android.TripRecordingService.Start(Platform.AppContext, vehicleId, vehicleName, source, standstillMinutes);
#endif
    }

    public void StopRecording()
    {
#if ANDROID
        Platforms.Android.TripRecordingService.Stop(Platform.AppContext);
#endif
    }
}
