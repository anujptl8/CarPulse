using Android;
using Android.Bluetooth;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.Content;

namespace CarPulse.App.Platforms.Android;

public sealed record PairedBluetoothDevice(string Name, string Address);

public static class BluetoothDeviceHelper
{
    public static bool HasConnectPermission(Context ctx) =>
        OperatingSystem.IsAndroidVersionAtLeast(31)
            ? ContextCompat.CheckSelfPermission(ctx, Manifest.Permission.BluetoothConnect) == Permission.Granted
            : true;

    public static List<PairedBluetoothDevice> GetPairedDevices(Context ctx)
    {
        if (!HasConnectPermission(ctx)) return [];
        try
        {
            var mgr = ctx.GetSystemService(Context.BluetoothService) as BluetoothManager;
            var adapter = mgr?.Adapter ?? BluetoothAdapter.DefaultAdapter;
            if (adapter?.BondedDevices == null) return [];

            return adapter.BondedDevices
                .Where(d => !string.IsNullOrWhiteSpace(d.Address))
                .Select(d => new PairedBluetoothDevice(
                    string.IsNullOrWhiteSpace(d.Name) ? d.Address! : d.Name!,
                    d.Address!))
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }
}
