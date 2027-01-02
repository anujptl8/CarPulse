using Android.App;
using Android.Bluetooth;
using Android.Content;

namespace CarPulse.App.Platforms.Android;

[BroadcastReceiver(Name = "com.carpulse.app.BluetoothTripReceiver", Enabled = true, Exported = true)]
[IntentFilter([
    BluetoothDevice.ActionAclConnected,
    BluetoothDevice.ActionAclDisconnected,
    BluetoothHeadset.ActionConnectionStateChanged,
    BluetoothA2dp.ActionConnectionStateChanged
])]
public sealed class BluetoothTripReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent?.Action == null) return;
        if (!BluetoothDeviceHelper.HasConnectPermission(context)) return;

        BluetoothDevice? device;
        try
        {
            device = intent.GetParcelableExtra(BluetoothDevice.ExtraDevice, Java.Lang.Class.FromType(typeof(BluetoothDevice))) as BluetoothDevice;
        }
        catch { return; }

        var address = device?.Address;
        if (string.IsNullOrWhiteSpace(address)) return;

        var match = AutoStartPreferences.FindByAddress(address);
        if (match == null) return;

        var action = intent.Action;
        bool isConnectedEvent = action == BluetoothDevice.ActionAclConnected;
        bool isDisconnectedEvent = action == BluetoothDevice.ActionAclDisconnected;
        var profileTag = "ACL";

        if (action == BluetoothHeadset.ActionConnectionStateChanged || action == BluetoothA2dp.ActionConnectionStateChanged)
        {
            profileTag = action == BluetoothHeadset.ActionConnectionStateChanged ? "HFP" : "A2DP";
            var state = intent.GetIntExtra(IBluetoothProfile.ExtraState, -1);
            isConnectedEvent = state == (int)ProfileState.Connected;
            isDisconnectedEvent = state == (int)ProfileState.Disconnected;
        }

        if (isConnectedEvent)
        {
            AutoStartPreferences.ClearManualStopForAddress(match.Address);
            AutoStartPreferences.LogEvent($"{profileTag} connected ({match.VehicleName})");
            TripRecordingService.TryLaunchTripsScreen(context, match, profileTag);
            if (TripRecordingService.IsRunning)
                TripRecordingService.NotifyBtConnected(match.Address);
            else
                TripRecordingService.Start(context, match.VehicleId, match.VehicleName, "AutoBT", match.StandstillMinutes, startedFromBackgroundWake: true);
        }
        else if (isDisconnectedEvent)
        {
            AutoStartPreferences.ClearManualStopForAddress(match.Address);
            AutoStartPreferences.LogEvent($"{profileTag} disconnected ({match.VehicleName})");
            TripRecordingService.NotifyBtDisconnected(context, match.Address);
        }
    }
}
