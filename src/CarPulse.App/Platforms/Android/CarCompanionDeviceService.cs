using Android.App;
using Android.Companion;
using Android.Content;

namespace CarPulse.App.Platforms.Android;

/// <summary>
/// Bound by Android when a linked car Bluetooth device connects or disconnects,
/// even if Car Pulse was closed or swiped away from Recents.
/// </summary>
[Service(
    Name = "com.carpulse.app.CarCompanionDeviceService",
    Exported = true,
    Permission = "android.permission.BIND_COMPANION_DEVICE_SERVICE")]
[IntentFilter(["android.companion.CompanionDeviceService"])]
public sealed class CarCompanionDeviceService : CompanionDeviceService
{
    public override void OnDeviceAppeared(string address)
    {
        HandleAppeared(address);
    }

    public override void OnDeviceAppeared(AssociationInfo associationInfo)
    {
        HandleAppeared(associationInfo.DeviceMacAddress?.ToString());
    }

    public override void OnDeviceDisappeared(string address)
    {
        HandleDisappeared(address);
    }

    public override void OnDeviceDisappeared(AssociationInfo associationInfo)
    {
        HandleDisappeared(associationInfo.DeviceMacAddress?.ToString());
    }

    private void HandleAppeared(string? address)
    {
        var match = AutoStartPreferences.FindByAddress(address);
        if (match == null) return;

        AutoStartPreferences.ClearManualStopForAddress(match.Address);
        AutoStartPreferences.LogEvent($"CDM appeared ({match.VehicleName})");
        TripRecordingService.TryLaunchTripsScreen(this, match, "CDM");
        if (TripRecordingService.IsRunning)
        {
            TripRecordingService.NotifyBtConnected(match.Address);
            return;
        }

        TripRecordingService.Start(this, match.VehicleId, match.VehicleName, "AutoBT", match.StandstillMinutes, startedFromBackgroundWake: true);
    }

    private void HandleDisappeared(string? address)
    {
        var match = AutoStartPreferences.FindByAddress(address);
        if (match == null) return;

        AutoStartPreferences.ClearManualStopForAddress(match.Address);
        AutoStartPreferences.LogEvent($"CDM disappeared ({match.VehicleName})");
        TripRecordingService.NotifyBtDisconnected(this, match.Address);
    }
}
