using Android.App;
using Android.Bluetooth;
using Android.Content;
using CarPulse.App.Data;

namespace CarPulse.App.Platforms.Android;

[BroadcastReceiver(Name = "com.carpulse.app.BluetoothTripReceiver", Enabled = true, Exported = true)]
[IntentFilter([BluetoothDevice.ActionAclConnected, BluetoothDevice.ActionAclDisconnected])]
public sealed class BluetoothTripReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent?.Action == null) return;
        if (!BluetoothDeviceHelper.HasConnectPermission(context)) return;

        BluetoothDevice? device = null;
        try
        {
            device = intent.GetParcelableExtra(BluetoothDevice.ExtraDevice, Java.Lang.Class.FromType(typeof(BluetoothDevice))) as BluetoothDevice;
        }
        catch { return; }

        var address = device?.Address;
        if (string.IsNullOrWhiteSpace(address)) return;

        var pending = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                var db = new CarPulseDatabase();
                var vehicles = await db.GetVehiclesAsync();
                var match = vehicles.FirstOrDefault(v =>
                    v.AutoRecordOnBluetooth &&
                    string.Equals(v.BluetoothDeviceAddress, address, StringComparison.OrdinalIgnoreCase));
                if (match == null) return;

                if (intent.Action == BluetoothDevice.ActionAclConnected)
                {
                    if (TripRecordingService.HasLocationPermission(context))
                        TripRecordingService.Start(context, match.Id, match.Name, "AutoBT", match.AutoStopStandstillMinutes);
                    else
                        TripRecordingService.PostTapToStartNotification(context, match.Id, match.Name, match.AutoStopStandstillMinutes);
                }
                else if (intent.Action == BluetoothDevice.ActionAclDisconnected)
                {
                    TripRecordingService.RequestBtDisconnect(context);
                }
            }
            catch { }
            finally
            {
                pending?.Finish();
            }
        });
    }
}
