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

[Service(Name = "com.carpulse.app.TripRecordingService", Exported = false, ForegroundServiceType = ForegroundService.TypeConnectedDevice | ForegroundService.TypeLocation)]
public sealed class TripRecordingService : Service, ILocationListener
{
    public const string ActionStart = "com.carpulse.app.TRIP_START";
    public const string ActionStop = "com.carpulse.app.TRIP_STOP";
    public const string ActionBtDisconnect = "com.carpulse.app.TRIP_BT_DISCONNECT";
    private const long BtDisconnectGraceMs = 45_000;
    public const string ExtraVehicleId = "vehicle_id";
    public const string ExtraVehicleName = "vehicle_name";
    public const string ExtraSource = "source";
    public const string ExtraStandstillMin = "standstill_min";
    public const string ExtraManualStop = "manual_stop";

    public static bool IsRunning { get; private set; }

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
    private Java.Lang.Runnable? _btDisconnectRunnable;
    private bool _waitingBtReconnect;
    private DateTime? _btDisconnectedAtUtc;

    public static bool HasLocationPermission(Context ctx) =>
        ContextCompat.CheckSelfPermission(ctx, Manifest.Permission.AccessFineLocation) == Permission.Granted ||
        ContextCompat.CheckSelfPermission(ctx, Manifest.Permission.AccessCoarseLocation) == Permission.Granted;

    public static bool HasBackgroundLocationPermission(Context ctx) =>
        !OperatingSystem.IsAndroidVersionAtLeast(29) ||
        ContextCompat.CheckSelfPermission(ctx, Manifest.Permission.AccessBackgroundLocation) == Permission.Granted;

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

    public static bool IsBatteryUnrestricted(Context ctx)
    {
        try
        {
            var pm = ctx.GetSystemService(PowerService) as PowerManager;
            return pm?.IsIgnoringBatteryOptimizations(ctx.PackageName) == true;
        }
        catch { return false; }
    }

    public static void OpenBatterySettings(Context ctx)
    {
        try
        {
            var i = new Intent(global::Android.Provider.Settings.ActionIgnoreBatteryOptimizationSettings);
            i.SetFlags(ActivityFlags.NewTask);
            ctx.StartActivity(i);
        }
        catch
        {
            try
            {
                var i = new Intent(global::Android.Provider.Settings.ActionApplicationDetailsSettings,
                    global::Android.Net.Uri.Parse($"package:{ctx.PackageName}"));
                i.SetFlags(ActivityFlags.NewTask);
                ctx.StartActivity(i);
            }
            catch { }
        }
    }

    public static void RequestIgnoreBatteryOptimizations(Context ctx)
    {
        if (IsBatteryUnrestricted(ctx)) return;
        try
        {
            var i = new Intent(global::Android.Provider.Settings.ActionRequestIgnoreBatteryOptimizations,
                global::Android.Net.Uri.Parse($"package:{ctx.PackageName}"));
            i.SetFlags(ActivityFlags.NewTask);
            ctx.StartActivity(i);
        }
        catch
        {
            OpenBatterySettings(ctx);
        }
    }

    public static void Start(Context ctx, string vehicleId, string vehicleName, string source, int standstillMin, bool startedFromBackgroundWake = false)
    {
        if (!HasLocationPermission(ctx))
        {
            AutoStartPreferences.LogEvent($"Skipped ({vehicleName}): location permission missing");
            if (startedFromBackgroundWake || !MainActivity.IsInForeground)
                PostTapToStartNotification(ctx, vehicleId, vehicleName, standstillMin);
            return;
        }

        if (!IsLocationEnabled(ctx))
        {
            AutoStartPreferences.LogEvent($"Skipped ({vehicleName}): phone Location toggle is OFF");
            // Never post a notification bar alert for GPS-off; prompt on screen instead.
            IPlatformApplication.Current?.Services.GetService<TripRecorderManager>()
                ?.RequestGpsPrompt(vehicleId, vehicleName, Math.Max(2, standstillMin));
            return;
        }

        if ((startedFromBackgroundWake || !MainActivity.IsInForeground) && !HasBackgroundLocationPermission(ctx))
        {
            AutoStartPreferences.LogEvent($"Blocked ({vehicleName}): set Location to 'Allow all the time'");
            PostTapToStartNotification(ctx, vehicleId, vehicleName, standstillMin);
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
        catch (ForegroundServiceStartNotAllowedException ex)
        {
            AutoStartPreferences.LogEvent($"Blocked ({vehicleName}): background start denied ({ex.GetType().Name})");
            PostTapToStartNotification(ctx, vehicleId, vehicleName, standstillMin);
        }
        catch (Exception ex)
        {
            AutoStartPreferences.LogEvent($"Start error ({vehicleName}): {ex.Message}");
            PostTapToStartNotification(ctx, vehicleId, vehicleName, standstillMin);
        }
    }

    public static void Stop(Context ctx, bool isManual = false)
    {
        var intent = new Intent(ctx, typeof(TripRecordingService));
        intent.SetAction(ActionStop);
        intent.PutExtra(ExtraManualStop, isManual);
        try { ctx.StartService(intent); } catch { }
    }

    public static void RequestBtDisconnect(Context ctx)
    {
        var intent = new Intent(ctx, typeof(TripRecordingService));
        intent.SetAction(ActionBtDisconnect);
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
            if (intent?.GetBooleanExtra(ExtraManualStop, false) == true && _isRecording)
            {
                AutoStartPreferences.SetManualStopForVehicle(_vehicleId);
                AutoStartPreferences.LogEvent($"Stopped manually ({_vehicleName})");
            }
            CancelBtDisconnectGrace();
            _ = FinishAndSaveAsync();
            return StartCommandResult.NotSticky;
        }

        if (action == ActionBtDisconnect)
        {
            if (_isRecording && !_waitingBtReconnect)
            {
                // 45s grace window prevents ignition-crank Bluetooth blips from splitting one drive.
                _waitingBtReconnect = true;
                _btDisconnectedAtUtc = DateTime.UtcNow;
                _uiHandler ??= new Handler(Looper.MainLooper!);
                _btDisconnectRunnable = new Java.Lang.Runnable(() =>
                {
                    if (_isRecording && _waitingBtReconnect)
                        _ = FinishAndSaveAsync(endedByBtDisconnect: true);
                });
                _uiHandler.PostDelayed(_btDisconnectRunnable, BtDisconnectGraceMs);
                UpdateNotification();
            }
            return StartCommandResult.Sticky;
        }

        if (!HasLocationPermission(this))
        {
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        if (_isRecording)
        {
            // Reconnected inside the 45s grace window — keep recording the same trip!
            if (_waitingBtReconnect)
            {
                CancelBtDisconnectGrace();
                UpdateNotification();
            }
            return StartCommandResult.Sticky;
        }

        CancelBtDisconnectGrace();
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
            IsRunning = true;

            EnsureChannel(this);
            var notif = BuildNotification();
            try
            {
                var fgsType = ForegroundService.TypeLocation;
                if (OperatingSystem.IsAndroidVersionAtLeast(29) && BluetoothDeviceHelper.HasConnectPermission(this))
                    fgsType |= ForegroundService.TypeConnectedDevice;
                StartForeground(NotificationId, notif, fgsType);
            }
            catch (Exception ex)
            {
                _isRecording = false;
                IsRunning = false;
                AutoStartPreferences.LogEvent($"StartForeground failed ({_vehicleName}): {ex.Message}");
                PostTapToStartNotification(this, _vehicleId, _vehicleName, _standstillMin);
                StopSelf();
                return StartCommandResult.NotSticky;
            }

            AutoStartPreferences.LogEvent($"Recording started ({_vehicleName}, {_source})");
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

        if (count == 1 || count % 5 == 0)
            _ = PersistTempTrackAsync();

        PublishSnapshot();
    }

    private void CancelBtDisconnectGrace()
    {
        _waitingBtReconnect = false;
        _btDisconnectedAtUtc = null;
        if (_btDisconnectRunnable != null)
        {
            _uiHandler?.RemoveCallbacks(_btDisconnectRunnable);
            _btDisconnectRunnable = null;
        }
    }

    public void OnProviderDisabled(string provider) { }
    public void OnProviderEnabled(string provider) { }
    public void OnStatusChanged(string? provider, Availability status, Bundle? extras) { }

    private async Task PersistTempTrackAsync()
    {
        List<TripPoint> copy;
        lock (_ptsLock) copy = [.. _points];
        await TripRecorderManager.PersistTempAsync(_vehicleId, _source, _standstillMin, copy);
    }

    private void PublishSnapshot()
    {
        var mgr = IPlatformApplication.Current?.Services.GetService<TripRecorderManager>();
        if (mgr == null) return;
        List<TripPoint> copy;
        lock (_ptsLock) copy = [.. _points];
        mgr.Publish(new LiveTripSnapshot(true, _vehicleId, _vehicleName, _source, _startedAtUtc, _distanceKm, _lastSpeedKmh, _lastAccuracyM, copy));
    }

    private async Task FinishAndSaveAsync(bool endedByBtDisconnect = false)
    {
        if (!_isRecording)
        {
            StopSelf();
            return;
        }
        var btCutUtc = endedByBtDisconnect ? _btDisconnectedAtUtc : null;
        _isRecording = false;
        IsRunning = false;
        CancelBtDisconnectGrace();
        _tickRunnable = null;
        _uiHandler?.RemoveCallbacksAndMessages(null);

        try { _locationManager?.RemoveUpdates(this); } catch { }
        try { if (_wakeLock?.IsHeld == true) _wakeLock.Release(); } catch { }

        List<TripPoint> captured;
        lock (_ptsLock) captured = [.. _points];

        // Drop stationary GPS fixes captured during the 45s Bluetooth-disconnect grace window
        // so parked time starts when the car turned off instead of counting as idle.
        if (btCutUtc.HasValue && captured.Count > 2)
        {
            while (captured.Count > 2 && captured[^1].TimestampUtc > btCutUtc.Value && captured[^1].SpeedKmh < 2.0)
                captured.RemoveAt(captured.Count - 1);
        }
        TripRecorderManager.DeleteTemp();

        var state = IPlatformApplication.Current?.Services.GetService<AppStateService>();
        if (state != null)
            await TripRecorderManager.SaveRecordedTrackAsync(state, _vehicleId, _source, _standstillMin, captured);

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
        var contentText = _waitingBtReconnect
            ? "Bluetooth disconnected — ending in 45s unless reconnected"
            : $"{_distanceKm:0.0} km · {_lastSpeedKmh:0} km/h · {elapsed}";
        return new NotificationCompat.Builder(this, ChannelId)
            .SetSmallIcon(Resource.Mipmap.appicon)
            .SetContentTitle($"Recording · {_vehicleName}")
            .SetContentText(contentText)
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
        IsRunning = false;
        try { _locationManager?.RemoveUpdates(this); } catch { }
        try { if (_wakeLock?.IsHeld == true) _wakeLock.Release(); } catch { }
        _uiHandler?.RemoveCallbacksAndMessages(null);
        base.OnDestroy();
    }
}
