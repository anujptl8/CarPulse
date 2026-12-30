using System.Text.Json;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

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

public sealed record PendingGpsPrompt(string VehicleId, string VehicleName, int StandstillMinutes);

public sealed class ActiveTripBackup
{
    public string VehicleId { get; set; } = string.Empty;
    public string Source { get; set; } = "Manual";
    public int StandstillMinutes { get; set; } = 15;
    public List<TripPoint> Points { get; set; } = [];
}

public sealed class TripRecorderManager
{
    public const double MinSavedTripKm = 0.15; // Ignore engine-on driveway/car-wash drift (< 150 m)

    public event Action<LiveTripSnapshot>? StateChanged;
    public event Action<PendingGpsPrompt>? GpsRequired;

    public LiveTripSnapshot Current { get; private set; } = new(false, string.Empty, string.Empty, "Manual", DateTime.UtcNow, 0, 0, 0, []);
    public PendingGpsPrompt? PendingGps { get; private set; }

    public static string TempTrackPath => Path.Combine(FileSystem.AppDataDirectory, "active_trip_points.json");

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

    public void RequestGpsPrompt(string vehicleId, string vehicleName, int standstillMinutes)
    {
        var req = new PendingGpsPrompt(vehicleId, vehicleName, standstillMinutes);
        PendingGps = req;
        GpsRequired?.Invoke(req);
    }

    public PendingGpsPrompt? ConsumePendingGps()
    {
        var p = PendingGps;
        PendingGps = null;
        return p;
    }

    private bool _btCheckInFlight;

    public void StartRecording(string vehicleId, string vehicleName, string source = "Manual", int standstillMinutes = 15)
    {
#if ANDROID
        Platforms.Android.AutoStartPreferences.ClearManualStopForAddress(
            Platforms.Android.AutoStartPreferences.GetWatchedVehicles()
                .FirstOrDefault(v => string.Equals(v.VehicleId, vehicleId, StringComparison.OrdinalIgnoreCase))?.Address);
        Platforms.Android.TripRecordingService.Start(Platform.AppContext, vehicleId, vehicleName, source, standstillMinutes);
#endif
    }

    public void StopRecording(bool isManual = true)
    {
#if ANDROID
        Platforms.Android.TripRecordingService.Stop(Platform.AppContext, isManual);
#endif
    }

    /// <summary>
    /// Checks whether any configured auto-record vehicle is ALREADY connected via Bluetooth
    /// (Headset/HFP, A2DP, GATT, or classic BT) when the app starts, resumes, or opens Trips.
    /// </summary>
    public async Task<bool> CheckActiveBluetoothAndMaybeStartAsync(AppStateService state, string triggerReason)
    {
#if ANDROID
        if (_btCheckInFlight || Current.IsRecording || Platforms.Android.TripRecordingService.IsRunning)
            return false;

        _btCheckInFlight = true;
        try
        {
            var watched = Platforms.Android.AutoStartPreferences.GetWatchedVehicles();
            if (watched.Count == 0)
            {
                await state.SyncBluetoothWatchListAsync();
                watched = Platforms.Android.AutoStartPreferences.GetWatchedVehicles();
            }
            if (watched.Count == 0) return false;
            if (!Platforms.Android.BluetoothDeviceHelper.HasConnectPermission(Platform.AppContext)) return false;

            var active = await Platforms.Android.BluetoothDeviceHelper.FindConnectedWatchedVehicleAsync(Platform.AppContext, watched);
            if (active == null) return false;

            if (Platforms.Android.AutoStartPreferences.IsManuallyStoppedForAddress(active.Vehicle.Address))
                return false;

            if (Current.IsRecording || Platforms.Android.TripRecordingService.IsRunning)
                return false;

            if (!Platforms.Android.TripRecordingService.HasLocationPermission(Platform.AppContext))
            {
                Platforms.Android.AutoStartPreferences.LogEvent($"{triggerReason}: {active.Vehicle.VehicleName} ({active.Profile}) connected, location permission missing");
                return false;
            }

            if (!Platforms.Android.TripRecordingService.IsLocationEnabled(Platform.AppContext))
            {
                Platforms.Android.AutoStartPreferences.LogEvent($"{triggerReason}: {active.Vehicle.VehicleName} ({active.Profile}) connected, Location OFF → prompting");
                RequestGpsPrompt(active.Vehicle.VehicleId, active.Vehicle.VehicleName, active.Vehicle.StandstillMinutes);
                return false;
            }

            Platforms.Android.AutoStartPreferences.LogEvent($"{triggerReason}: {active.Vehicle.VehicleName} ({active.Profile}) already connected → starting");
            Platforms.Android.TripRecordingService.Start(
                Platform.AppContext,
                active.Vehicle.VehicleId,
                active.Vehicle.VehicleName,
                "AutoBT",
                active.Vehicle.StandstillMinutes,
                startedFromBackgroundWake: false);
            return true;
        }
        catch (Exception ex)
        {
            Platforms.Android.AutoStartPreferences.LogEvent($"{triggerReason}: BT check error ({ex.Message})");
            return false;
        }
        finally
        {
            _btCheckInFlight = false;
        }
#else
        await Task.CompletedTask;
        return false;
#endif
    }

    public static async Task PersistTempAsync(string vehicleId, string source, int standstillMin, IReadOnlyList<TripPoint> points)
    {
        try
        {
            var payload = new ActiveTripBackup
            {
                VehicleId = vehicleId,
                Source = source,
                StandstillMinutes = standstillMin,
                Points = [.. points]
            };
            await File.WriteAllTextAsync(TempTrackPath, JsonSerializer.Serialize(payload));
        }
        catch { }
    }

    public static void DeleteTemp()
    {
        try
        {
            if (File.Exists(TempTrackPath)) File.Delete(TempTrackPath);
        }
        catch { }
    }

    /// <summary>
    /// Recovers an interrupted trip if Android killed the background recording service mid-drive.
    /// </summary>
    public async Task<TripEntry?> RecoverInterruptedTripAsync(AppStateService state)
    {
        if (Current.IsRecording || !File.Exists(TempTrackPath)) return null;
        try
        {
            var json = await File.ReadAllTextAsync(TempTrackPath);
            DeleteTemp();
            if (string.IsNullOrWhiteSpace(json)) return null;

            ActiveTripBackup? backup = null;
            if (json.TrimStart().StartsWith('['))
            {
                var legacyPts = JsonSerializer.Deserialize<List<TripPoint>>(json) ?? [];
                backup = new ActiveTripBackup { Points = legacyPts };
            }
            else
            {
                backup = JsonSerializer.Deserialize<ActiveTripBackup>(json);
            }

            if (backup?.Points == null || backup.Points.Count < 2) return null;
            return await SaveRecordedTrackAsync(state, backup.VehicleId, backup.Source, backup.StandstillMinutes, backup.Points);
        }
        catch
        {
            DeleteTemp();
            return null;
        }
    }

    public static async Task<TripEntry?> SaveRecordedTrackAsync(
        AppStateService state,
        string vehicleId,
        string source,
        int standstillMin,
        IReadOnlyList<TripPoint> captured)
    {
        var cleaned = TripAnalyticsService.CleanPoints(captured);
        if (cleaned.Count < 2) return null;

        var metrics = TripAnalyticsService.AnalyzeTrack(cleaned, stopThresholdMinutes: Math.Max(5, standstillMin));
        if (metrics.DistanceKm < MinSavedTripKm) return null;

        var vId = vehicleId;
        if (string.IsNullOrWhiteSpace(vId))
            vId = (await state.EnsureActiveVehicleAsync()).Id;

        var zones = await state.Database.GetPrivacyZonesAsync();
        var savedPlaces = await state.Database.GetSavedPlacesAsync();
        var startPlace = await PlaceLookupService.ResolveFriendlyPlaceAsync(cleaned[0].Lat, cleaned[0].Lon, zones, state.Settings.TripLookupPlaceNames, savedPlaces);
        var endPlace = await PlaceLookupService.ResolveFriendlyPlaceAsync(cleaned[^1].Lat, cleaned[^1].Lon, zones, state.Settings.TripLookupPlaceNames, savedPlaces);

        var fuelEntries = await state.Database.GetFuelEntriesAsync(vId);
        double? estCost = null;
        var recent = fuelEntries.FirstOrDefault(f => f.ComputedCostPerKm is > 0);
        if (recent?.ComputedCostPerKm is > 0)
            estCost = Math.Round(recent.ComputedCostPerKm.Value * metrics.DistanceKm, 0);

        var trip = new TripEntry
        {
            VehicleId = vId,
            Category = "Personal",
            StartPlace = startPlace,
            EndPlace = endPlace,
            StartedAtUtc = cleaned[0].TimestampUtc,
            EndedAtUtc = cleaned[^1].TimestampUtc,
            DistanceKm = metrics.DistanceKm,
            EstimatedFuelCost = estCost,
            TotalSeconds = metrics.TotalSeconds,
            MovingSeconds = metrics.MovingSeconds,
            IdleSeconds = metrics.IdleSeconds,
            AvgSpeedKmh = metrics.AvgSpeedKmh,
            CruisingSpeedKmh = metrics.CruisingSpeedKmh,
            MaxSpeedKmh = metrics.MaxSpeedKmh,
            ElevationGainM = metrics.ElevationGainM,
            ElevationLossM = metrics.ElevationLossM,
            HardBrakes = metrics.Events.Count(e => e.Kind == TripEventKind.HardBrake),
            HardAccels = metrics.Events.Count(e => e.Kind == TripEventKind.HardAccel),
            StopCount = metrics.Stops.Count,
            LegCount = 1,
            LastLegDistanceKm = metrics.DistanceKm,
            FluidityScore = metrics.FluidityScore,
            StartLat = cleaned[0].Lat,
            StartLon = cleaned[0].Lon,
            EndLat = cleaned[^1].Lat,
            EndLon = cleaned[^1].Lon,
            RecordedViaGps = true,
            Source = string.IsNullOrWhiteSpace(source) ? "Manual" : source
        };

        TripEntry savedTrip = trip;
        if (state.Settings.TripAutoClubEnabled)
        {
            var recentTrips = await state.Database.GetTripsAsync(vId);
            var prevTrip = recentTrips.FirstOrDefault();
            if (prevTrip != null && TripAnalyticsService.CanClubTrips(
                    prevTrip,
                    trip,
                    state.Settings.TripClubMaxLegKm,
                    state.Settings.TripClubMaxGapMinutes,
                    state.Settings.TripClubMaxSpanMinutes))
            {
                var prevPts = await state.Database.GetTripTrackAsync(prevTrip.Id);
                var (merged, mergedPts) = TripAnalyticsService.MergeTwoTrips(prevTrip, prevPts, trip, cleaned);
                await state.Database.SaveTripAsync(merged);
                await state.Database.SaveTripTrackAsync(merged.Id, vId, mergedPts);
                savedTrip = merged;
            }
            else
            {
                await state.Database.SaveTripAsync(trip);
                await state.Database.SaveTripTrackAsync(trip.Id, vId, cleaned);
            }
        }
        else
        {
            await state.Database.SaveTripAsync(trip);
            await state.Database.SaveTripTrackAsync(trip.Id, vId, cleaned);
        }

        await state.Database.SaveParkedLocationAsync(new ParkedLocation
        {
            VehicleId = vId,
            Lat = cleaned[^1].Lat,
            Lon = cleaned[^1].Lon,
            ParkedAtUtc = cleaned[^1].TimestampUtc,
            TripId = savedTrip.Id,
            PlaceLabel = endPlace
        });
        state.NotifyDataChanged();
        return savedTrip;
    }
}
