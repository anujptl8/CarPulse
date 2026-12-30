using Android.App;
using Android.Companion;
using Android.Content;
using Android.Content.PM;

namespace CarPulse.App.Platforms.Android;

/// <summary>
/// Official Android 12+ (API 31+) Companion Device presence helper.
/// Linking a paired car Bluetooth address grants Car Pulse permission to wake up
/// and start background trip recording when the phone connects to the car.
/// </summary>
public static class CompanionDeviceHelper
{
    public const int AssociateRequestCode = 9421;
    private static TaskCompletionSource<(bool Ok, string Message)>? _pendingAssociateTcs;
    private static string _pendingTargetAddress = string.Empty;
    private static string _pendingTargetName = string.Empty;

    public static bool IsSupported(Context ctx) =>
        OperatingSystem.IsAndroidVersionAtLeast(31) &&
        ctx.PackageManager?.HasSystemFeature(PackageManager.FeatureCompanionDeviceSetup) == true;

    public static List<string> GetAssociatedAddresses(Context ctx)
    {
        var result = new List<string>();
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return result;
        try
        {
            var cdm = ctx.GetSystemService(Context.CompanionDeviceService) as CompanionDeviceManager;
            if (cdm == null) return result;
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                foreach (var info in cdm.MyAssociations ?? [])
                {
                    var mac = info.DeviceMacAddress?.ToString();
                    if (!string.IsNullOrWhiteSpace(mac))
                        result.Add(mac.ToUpperInvariant());
                }
            }
            else
            {
#pragma warning disable CA1422
                foreach (var mac in cdm.Associations ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(mac))
                        result.Add(mac.ToUpperInvariant());
                }
#pragma warning restore CA1422
            }
        }
        catch { }
        return result;
    }

    public static bool IsAddressAssociated(Context ctx, string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        return GetAssociatedAddresses(ctx)
            .Any(a => string.Equals(a, address.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static void StartObservingAllWatched(Context ctx)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return;
        try
        {
            var cdm = ctx.GetSystemService(Context.CompanionDeviceService) as CompanionDeviceManager;
            if (cdm == null) return;
            var associated = GetAssociatedAddresses(ctx);
            foreach (var w in AutoStartPreferences.GetWatchedVehicles())
            {
                if (!associated.Any(a => string.Equals(a, w.Address, StringComparison.OrdinalIgnoreCase)))
                    continue;
                try
                {
                    cdm.StartObservingDevicePresence(w.Address.ToUpperInvariant());
                }
                catch { }
            }
        }
        catch { }
    }

    public static Task<(bool Ok, string Message)> RequestAssociateAsync(Activity activity, string address, string deviceName)
    {
        if (!IsSupported(activity))
            return Task.FromResult((false, "Companion Device setup is not available on this phone."));
        if (string.IsNullOrWhiteSpace(address))
            return Task.FromResult((false, "Select your car Bluetooth device in My Garage first."));

        var normalized = address.Trim().ToUpperInvariant();
        if (IsAddressAssociated(activity, normalized))
        {
            StartObservingAllWatched(activity);
            AutoStartPreferences.LogEvent($"CDM presence ensured for {deviceName}");
            return Task.FromResult((true, $"{deviceName} is already linked for background auto-start."));
        }

        _pendingAssociateTcs?.TrySetResult((false, "Cancelled."));
        var tcs = new TaskCompletionSource<(bool Ok, string Message)>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingAssociateTcs = tcs;
        _pendingTargetAddress = normalized;
        _pendingTargetName = deviceName;

        try
        {
            var cdm = activity.GetSystemService(Context.CompanionDeviceService) as CompanionDeviceManager;
            if (cdm == null)
                return Task.FromResult((false, "Companion Device Manager unavailable."));

            var filter = new BluetoothDeviceFilter.Builder()
                .SetAddress(normalized)
                .Build();
            var request = new AssociationRequest.Builder()
                .AddDeviceFilter(filter)
                .SetSingleDevice(true)
                .Build();

            var callback = new AssociateCallback(activity, tcs);
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                var executor = activity.MainExecutor ?? Java.Util.Concurrent.Executors.NewSingleThreadExecutor()!;
                cdm.Associate(request, executor, callback);
            }
            else
            {
#pragma warning disable CA1422
                cdm.Associate(request, callback, null);
#pragma warning restore CA1422
            }
        }
        catch (Exception ex)
        {
            AutoStartPreferences.LogEvent($"CDM associate error: {ex.Message}");
            tcs.TrySetResult((false, ex.Message));
        }

        return tcs.Task;
    }

    public static void HandleActivityResult(Activity activity, int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != AssociateRequestCode || _pendingAssociateTcs == null) return;
        var tcs = _pendingAssociateTcs;
        _pendingAssociateTcs = null;

        if (resultCode != Result.Ok)
        {
            AutoStartPreferences.LogEvent($"CDM link cancelled ({_pendingTargetName})");
            tcs.TrySetResult((false, "Background link was cancelled."));
            return;
        }

        try
        {
            var cdm = activity.GetSystemService(Context.CompanionDeviceService) as CompanionDeviceManager;
            cdm?.StartObservingDevicePresence(_pendingTargetAddress);
            AutoStartPreferences.LogEvent($"CDM linked & observing {_pendingTargetName}");
            tcs.TrySetResult((true, $"{_pendingTargetName} linked for automatic background trip recording."));
        }
        catch (Exception ex)
        {
            AutoStartPreferences.LogEvent($"CDM observe failed: {ex.Message}");
            tcs.TrySetResult((false, ex.Message));
        }
    }

    private sealed class AssociateCallback(Activity activity, TaskCompletionSource<(bool Ok, string Message)> tcs)
        : CompanionDeviceManager.Callback
    {
        public override void OnDeviceFound(IntentSender chooserLauncher)
        {
            try
            {
                activity.StartIntentSenderForResult(chooserLauncher, AssociateRequestCode, null, 0, 0, 0);
            }
            catch (Exception ex)
            {
                _pendingAssociateTcs = null;
                tcs.TrySetResult((false, ex.Message));
            }
        }

        public override void OnAssociationPending(IntentSender intentSender)
        {
            try
            {
                activity.StartIntentSenderForResult(intentSender, AssociateRequestCode, null, 0, 0, 0);
            }
            catch (Exception ex)
            {
                _pendingAssociateTcs = null;
                tcs.TrySetResult((false, ex.Message));
            }
        }

        public override void OnAssociationCreated(AssociationInfo associationInfo)
        {
            try
            {
                var mac = associationInfo.DeviceMacAddress?.ToString()?.ToUpperInvariant() ?? _pendingTargetAddress;
                var cdm = activity.GetSystemService(Context.CompanionDeviceService) as CompanionDeviceManager;
                if (!string.IsNullOrWhiteSpace(mac))
                    cdm?.StartObservingDevicePresence(mac);
                AutoStartPreferences.LogEvent($"CDM created & observing {_pendingTargetName}");
                _pendingAssociateTcs = null;
                tcs.TrySetResult((true, $"{_pendingTargetName} linked for automatic background trip recording."));
            }
            catch (Exception ex)
            {
                _pendingAssociateTcs = null;
                tcs.TrySetResult((false, ex.Message));
            }
        }

        public override void OnFailure(Java.Lang.ICharSequence? error)
        {
            var msg = error?.ToString() ?? "Could not link Bluetooth device.";
            AutoStartPreferences.LogEvent($"CDM failure: {msg}");
            _pendingAssociateTcs = null;
            tcs.TrySetResult((false, msg));
        }
    }
}
