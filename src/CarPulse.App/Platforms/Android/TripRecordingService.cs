using System.Text.Json;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Locations;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using CarPulse.App.Services;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Platforms.Android;

[Service(Name = "com.carpulse.app.TripRecordingService", Exported = false, ForegroundServiceType = ForegroundService.TypeLocation)]
public sealed class TripRecordingService : Service, ILocationListener
{
    public const string ActionStart = "com.carpulse.app.TRIP_START";
    public const string ActionStop = "com.carpulse.app.TRIP_STOP";
    public const string ExtraVehicleId = "vehicle_id";
    public const string ExtraVehicleName = "vehicle_name";
    public const string ExtraSource = "source";
    public const string ExtraStandstillMin = "standstill_min";

    private const string ChannelId = "carpulse_trips";
    private const int NotificationId = 4102;
    private const int MissedStartNotificationId = 4103;

    private LocationManager? _locationManager;
    private PowerManager.WakeLock? _wakeLock;
    private readonly List<TripPoint> _points = [];
    private readonly object _ptsLock = new();
    private bool _isRecording;
    private string _vehicleId = string.Empty;
    private string _vehicleName = "Vehicle";
    private string _source = "Manual";
    private int _standstillMin = 15;
    private DateTime _startedAtUtc = DateTime.UtcNow;
    private DateTime _lastMovingUtc = DateTime.UtcNow;
    private DateTime _lastGpsFixUtc = DateTime.MinValue;
    private double _distanceKm;
    private double _lastSpeedKmh;
    private double _lastAccuracyM;
    private Handler? _uiHandler;
    private Java.Lang.Runnable? _tickRunnable;

    private static string TempTrackPath => Path.Combine(FileSystem.AppDataDirectory, "active_trip_points.json");

    public static bool HasLocationPermission(Context ctx) =>
        ContextCompat.CheckSelfPermission(ctx, Manifest.Permission.AccessFineLocation) == Permission.Granted ||
        ContextCompat.CheckSelfPermission(ctx, Manifest.Permission.AccessCoarseLocation) == Permission.Granted;

    public static bool IsLocationEnabled(Context ctx)
    {
        try
        {
            var lm = ctx.GetSystemService(LocationService) as LocationManager;
            return lm?.IsLocationEnabled == true;
        }
        catch { return false; }
    }

    public static void OpenLocationSettings(Context ctx)
    {
        try
        {
            var i = new Intent(global::Android.Provider.Settings.ActionLocationSourceSettings);
            i.SetFlags(ActivityFlags.NewTask);
            ctx.StartActivity(i);
        }
        catch { }
    }

    public static void PostGpsOffNotification(Context ctx, string vehicleName)
    {
        EnsureChannel(ctx);
        var locIntent = new Intent(global::Android.Provider.Settings.ActionLocationSourceSettings);
        locIntent.SetFlags(ActivityFlags.NewTask);
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        var pi = PendingIntent.GetActivity(ctx, 4202, locIntent, flags);

        var notif = new NotificationCompat.Builder(ctx, ChannelId)
            .SetSmallIcon(Resource.Mipmap.appicon)
            .SetContentTitle($"Connected to {vehicleName} — GPS is off")
            .SetContentText("Tap to turn on Location so Car Pulse can record this drive.")
            .SetAutoCancel(true)
            .SetContentIntent(pi)
            .Build();

        if (notif != null)
            NotificationManagerCompat.From(ctx).Notify(MissedStartNotificationId, notif);
    }

    public static void Start(Context ctx, string vehicleId, string vehicleName, string source, int standstillMin)
    {
        if (!IsLocationEnabled(ctx))
        {
            PostGpsOffNotification(ctx, vehicleName);
            return;
        }

        var intent = new Intent(ctx, typeof(TripRecordingService));
        intent.SetAction(ActionStart);
        intent.PutExtra(ExtraVehicleId, vehicleId);
        intent.PutExtra(ExtraVehicleName, vehicleName);
        intent.PutExtra(ExtraSource, source);
        intent.PutExtra(ExtraStandstillMin, Math.Max(2, standstillMin));

        try
        {
            ctx.StartForegroundService(intent);
        }
        catch (Exception)
        {
            PostTapToStartNotification(ctx, vehicleId, vehicleName, standstillMin);
        }
    }

    public static void Stop(Context ctx)
    {
        var intent = new Intent(ctx, typeof(TripRecordingService));
        intent.SetAction(ActionStop);
        try { ctx.StartService(intent); } catch { }
    }

    public static void EnsureChannel(Context ctx)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        var mgr = ctx.GetSystemService(NotificationService) as NotificationManager;
        if (mgr == null) return;
        var ch = new NotificationChannel(ChannelId, "Trip Recording", NotificationImportance.Low)
        {
            Description = "Shows live trip recording status."
        };
        mgr.CreateNotificationChannel(ch);
    }

    public static void PostTapToStartNotification(Context ctx, string vehicleId, string vehicleName, int standstillMin)
    {
        EnsureChannel(ctx);
        var startIntent = new Intent(ctx, typeof(TripRecordingService));
        startIntent.SetAction(ActionStart);
        startIntent.PutExtra(ExtraVehicleId, vehicleId);
        startIntent.PutExtra(ExtraVehicleName, vehicleName);
        startIntent.PutExtra(ExtraSource, "AutoBT");
        startIntent.PutExtra(ExtraStandstillMin, Math.Max(2, standstillMin));

        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        var pi = PendingIntent.GetForegroundService(ctx, 4201, startIntent, flags);

        var notif = new NotificationCompat.Builder(ctx, ChannelId)
            .SetSmallIcon(Resource.Mipmap.appicon)
            .SetContentTitle($"Connected to {vehicleName}")
            .SetContentText("Tap to start recording this drive.")
            .SetAutoCancel(true)
            .SetContentIntent(pi)
            .Build();

        NotificationManagerCompat.From(ctx).Notify(MissedStartNotificationId, notif);
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var action = intent?.Action ?? ActionStart;
        if (action == ActionStop)
        {
            _ = FinishAndSaveAsync();
            return StartCommandResult.NotSticky;
        }

        if (!HasLocationPermission(this))
        {
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        if (!_isRecording)
        {
            _vehicleId = intent?.GetStringExtra(ExtraVehicleId) ?? string.Empty;
            _vehicleName = intent?.GetStringExtra(ExtraVehicleName) ?? "Vehicle";
            _source = intent?.GetStringExtra(ExtraSource) ?? "Manual";
            _standstillMin = Math.Clamp(intent?.GetIntExtra(ExtraStandstillMin, 15) ?? 15, 2, 120);
            _startedAtUtc = DateTime.UtcNow;
            _lastMovingUtc = _startedAtUtc;
            _lastGpsFixUtc = DateTime.MinValue;
            _distanceKm = 0;
            _lastSpeedKmh = 0;
            _lastAccuracyM = 0;
            lock (_ptsLock) _points.Clear();
            _isRecording = true;

            EnsureChannel(this);
            var notif = BuildNotification();
            StartForeground(NotificationId, notif, ForegroundService.TypeLocation);

            AcquireWakeLock();
            StartLocationUpdates();
            StartTicker();
            PublishSnapshot();
        }

        return StartCommandResult.Sticky;
    }

    private void AcquireWakeLock()
    {
        try
        {
            var pm = GetSystemService(PowerService) as PowerManager;
            _wakeLock = pm?.NewWakeLock(WakeLockFlags.Partial, "CarPulse:TripRecorder");
            _wakeLock?.Acquire(4 * 60 * 60 * 1000L);
        }
        catch { }
    }

    private void StartLocationUpdates()
    {
        _locationManager = GetSystemService(LocationService) as LocationManager;
        if (_locationManager == null) return;
        try
        {
            if (_locationManager.IsProviderEnabled(LocationManager.GpsProvider))
                _locationManager.RequestLocationUpdates(LocationManager.GpsProvider, 1500, 2f, this);
            if (_locationManager.IsProviderEnabled(LocationManager.NetworkProvider))
                _locationManager.RequestLocationUpdates(LocationManager.NetworkProvider, 5000, 10f, this);
        }
        catch { }
    }

    private void StartTicker()
    {
        _uiHandler = new Handler(Looper.MainLooper!);
        _tickRunnable = new Java.Lang.Runnable(() =>
        {
            if (!_isRecording) return;
            UpdateNotification();
            PublishSnapshot();

            // Auto-stop if standing still past configured minutes.
            if ((DateTime.UtcNow - _lastMovingUtc).TotalMinutes >= _standstillMin)
            {
                _ = FinishAndSaveAsync();
                return;
            }
            _uiHandler?.PostDelayed(_tickRunnable!, 2000);
        });
        _uiHandler.PostDelayed(_tickRunnable, 2000);
    }

    public void OnLocationChanged(global::Android.Locations.Location location)
    {
        if (!_isRecording) return;
        var nowUtc = DateTime.UtcNow;
        var isGps = string.Equals(location.Provider, LocationManager.GpsProvider, StringComparison.OrdinalIgnoreCase);
        if (isGps)
        {
            _lastGpsFixUtc = nowUtc;
        }
        else if ((nowUtc - _lastGpsFixUtc).TotalSeconds < 12)
        {
            // Skip coarse cell/Wi-Fi fixes while satellite GPS is locked.
            return;
        }

        var acc = location.HasAccuracy ? location.Accuracy : 25f;
        lock (_ptsLock)
        {
            var maxAcc = _points.Count == 0 ? 50f : 35f;
            if (acc > maxAcc) return;
        }

        var hasHwSpeed = location.HasSpeed && location.Speed >= 0;
        var spdKmh = hasHwSpeed ? Math.Max(0, location.Speed * 3.6) : 0;
        var pt = new TripPoint
        {
            TimestampUtc = DateTimeOffset.FromUnixTimeMilliseconds(location.Time > 0 ? location.Time : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).UtcDateTime,
            Lat = location.Latitude,
            Lon = location.Longitude,
            SpeedKmh = Math.Round(spdKmh, 1),
            AltitudeM = location.HasAltitude ? Math.Round(location.Altitude, 1) : null,
            AccuracyM = Math.Round(acc, 1),
            BearingDeg = location.HasBearing ? Math.Round(location.Bearing, 1) : null
        };

        int count;
        lock (_ptsLock)
        {
            if (_points.Count > 0)
            {
                var prev = _points[^1];
                var d = TripAnalyticsService.HaversineMeters(prev.Lat, prev.Lon, pt.Lat, pt.Lon);
                var dt = (pt.TimestampUtc - prev.TimestampUtc).TotalSeconds;
                if (d < 2 && dt < 10) return;
                if (!hasHwSpeed && dt >= 1.0 && acc <= 18f && d >= Math.Max(8, acc * 1.2))
                {
                    var implied = (d / dt) * 3.6;
                    if (implied <= 180)
                        pt.SpeedKmh = Math.Round(implied, 1);
                }
                if (pt.SpeedKmh >= 2.0 || d >= Math.Max(8, acc * 0.8))
                {
                    _distanceKm += d / 1000.0;
                    _lastMovingUtc = nowUtc;
                }
            }
            else
            {
                _lastMovingUtc = nowUtc;
            }
            _points.Add(pt);
            count = _points.Count;
            _lastSpeedKmh = pt.SpeedKmh;
            _lastAccuracyM = acc;
        }

        if (count % 10 == 0)
            _ = PersistTempTrackAsync();

        PublishSnapshot();
    }

    public void OnProviderDisabled(string provider) { }
    public void OnProviderEnabled(string provider) { }
    public void OnStatusChanged(string? provider, Availability status, Bundle? extras) { }

    private async Task PersistTempTrackAsync()
    {
        try
        {
            List<TripPoint> copy;
            lock (_ptsLock) copy = [.. _points];
            await File.WriteAllTextAsync(TempTrackPath, JsonSerializer.Serialize(copy));
        }
        catch { }
    }

    private void PublishSnapshot()
    {
        var mgr = IPlatformApplication.Current?.Services.GetService<TripRecorderManager>();
        if (mgr == null) return;
        List<TripPoint> copy;
        lock (_ptsLock) copy = [.. _points];
        mgr.Publish(new LiveTripSnapshot(true, _vehicleId, _vehicleName, _source, _startedAtUtc, _distanceKm, _lastSpeedKmh, _lastAccuracyM, copy));
    }

    private async Task FinishAndSaveAsync()
    {
        if (!_isRecording)
        {
            StopSelf();
            return;
        }
        _isRecording = false;
        _tickRunnable = null;
        _uiHandler?.RemoveCallbacksAndMessages(null);

        try { _locationManager?.RemoveUpdates(this); } catch { }
        try { if (_wakeLock?.IsHeld == true) _wakeLock.Release(); } catch { }

        List<TripPoint> captured;
        lock (_ptsLock) captured = [.. _points];

        try
        {
            if (File.Exists(TempTrackPath)) File.Delete(TempTrackPath);
        }
        catch { }

        var cleaned = TripAnalyticsService.CleanPoints(captured);
        if (cleaned.Count >= 2)
        {
            var metrics = TripAnalyticsService.AnalyzeTrack(cleaned, stopThresholdMinutes: Math.Max(5, _standstillMin));
            if (metrics.DistanceKm >= 0.05)
            {
                var state = IPlatformApplication.Current?.Services.GetService<AppStateService>();
                if (state != null)
                {
                    var vId = _vehicleId;
                    if (string.IsNullOrWhiteSpace(vId))
                        vId = (await state.EnsureActiveVehicleAsync()).Id;

                    var zones = await state.Database.GetPrivacyZonesAsync();
                    var startPlace = await PlaceLookupService.ResolveFriendlyPlaceAsync(cleaned[0].Lat, cleaned[0].Lon, zones, state.Settings.TripLookupPlaceNames);
                    var endPlace = await PlaceLookupService.ResolveFriendlyPlaceAsync(cleaned[^1].Lat, cleaned[^1].Lon, zones, state.Settings.TripLookupPlaceNames);

                    var fuelEntries = await state.Database.GetFuelEntriesAsync(vId);
                    double? estCost = null;
                    if (fuelEntries.Count > 0)
                    {
                        var recent = fuelEntries.FirstOrDefault(f => f.ComputedCostPerKm is > 0);
                        if (recent?.ComputedCostPerKm is > 0)
                            estCost = Math.Round(recent.ComputedCostPerKm.Value * metrics.DistanceKm, 0);
                    }

                    var title = !string.IsNullOrWhiteSpace(startPlace) && !string.IsNullOrWhiteSpace(endPlace)
                        ? $"{startPlace.Split(',')[0]} → {endPlace.Split(',')[0]}"
                        : $"Drive · {cleaned[0].TimestampUtc.ToLocalTime():dd MMM HH:mm}";

                    var trip = new TripEntry
                    {
                        VehicleId = vId,
                        Title = title,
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
                        Source = _source
                    };

                    var savedId = trip.Id;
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
                            savedId = merged.Id;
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
                        TripId = savedId,
                        PlaceLabel = endPlace
                    });
                    state.NotifyDataChanged();
                }
            }
        }

        IPlatformApplication.Current?.Services.GetService<TripRecorderManager>()?.MarkStopped();
        StopForeground(StopForegroundFlags.Remove);
        StopSelf();
    }

    private Notification BuildNotification()
    {
        var openIntent = new Intent(this, typeof(MainActivity));
        openIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        var openPi = PendingIntent.GetActivity(this, 4100, openIntent, flags);

        var stopIntent = new Intent(this, typeof(TripRecordingService));
        stopIntent.SetAction(ActionStop);
        var stopPi = PendingIntent.GetService(this, 4101, stopIntent, flags);

        var elapsed = TripAnalyticsService.FormatDuration((DateTime.UtcNow - _startedAtUtc).TotalSeconds);
        return new NotificationCompat.Builder(this, ChannelId)
            .SetSmallIcon(Resource.Mipmap.appicon)
            .SetContentTitle($"Recording · {_vehicleName}")
            .SetContentText($"{_distanceKm:0.0} km · {_lastSpeedKmh:0} km/h · {elapsed}")
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetContentIntent(openPi)
            .AddAction(0, "Stop", stopPi)
            .Build();
    }

    private void UpdateNotification()
    {
        try
        {
            var mgr = GetSystemService(NotificationService) as NotificationManager;
            mgr?.Notify(NotificationId, BuildNotification());
        }
        catch { }
    }

    public override void OnDestroy()
    {
        try { _locationManager?.RemoveUpdates(this); } catch { }
        try { if (_wakeLock?.IsHeld == true) _wakeLock.Release(); } catch { }
        _uiHandler?.RemoveCallbacksAndMessages(null);
        base.OnDestroy();
    }
}
