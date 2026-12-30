using Android;
using Android.Bluetooth;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.Content;

namespace CarPulse.App.Platforms.Android;

public sealed record PairedBluetoothDevice(string Name, string Address);
public sealed record ActiveBtMatch(WatchedBtVehicle Vehicle, string Profile);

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

    public static async Task<ActiveBtMatch?> FindConnectedWatchedVehicleAsync(Context ctx, IReadOnlyList<WatchedBtVehicle>? watched = null)
    {
        if (!HasConnectPermission(ctx)) return null;
        var targets = watched ?? AutoStartPreferences.GetWatchedVehicles();
        if (targets.Count == 0) return null;

        BluetoothManager? mgr;
        BluetoothAdapter? adapter;
        try
        {
            mgr = ctx.GetSystemService(Context.BluetoothService) as BluetoothManager;
            adapter = mgr?.Adapter ?? BluetoothAdapter.DefaultAdapter;
            if (adapter == null || !adapter.IsEnabled) return null;
        }
        catch
        {
            return null;
        }

        // 1. Check active Headset (HFP) and A2DP profiles via official profile proxies.
        foreach (var (profileType, label) in new[] { (ProfileType.Headset, "HFP"), (ProfileType.A2dp, "A2DP") })
        {
            var connected = await GetConnectedAddressesForProfileAsync(ctx, adapter, profileType);
            foreach (var addr in connected)
            {
                var hit = targets.FirstOrDefault(v => string.Equals(v.Address, addr, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return new ActiveBtMatch(hit, label);
            }
        }

        // 2. Check active GATT (BLE) devices.
        try
        {
            if (mgr != null)
            {
                foreach (var d in mgr.GetConnectedDevices(ProfileType.Gatt) ?? [])
                {
                    var hit = targets.FirstOrDefault(v => string.Equals(v.Address, d.Address, StringComparison.OrdinalIgnoreCase));
                    if (hit != null) return new ActiveBtMatch(hit, "BLE");
                }
            }
        }
        catch { }

        // 3. Classic Bluetooth fallback: check bonded device's live isConnected() state.
        try
        {
            foreach (var d in adapter.BondedDevices ?? [])
            {
                var hit = targets.FirstOrDefault(v => string.Equals(v.Address, d.Address, StringComparison.OrdinalIgnoreCase));
                if (hit == null) continue;
                if (IsClassicDeviceConnected(d))
                    return new ActiveBtMatch(hit, "BT");
            }
        }
        catch { }

        return null;
    }

    private static async Task<List<string>> GetConnectedAddressesForProfileAsync(Context ctx, BluetoothAdapter adapter, ProfileType profileType)
    {
        var tcs = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = new ProfileServiceListener(adapter, profileType, tcs);
        try
        {
            if (!adapter.GetProfileProxy(ctx, listener, profileType))
                return [];

            var completed = await Task.WhenAny(tcs.Task, Task.Delay(1500));
            return completed == tcs.Task ? await tcs.Task : [];
        }
        catch
        {
            return [];
        }
    }

    private static bool IsClassicDeviceConnected(BluetoothDevice device)
    {
        try
        {
            var cls = Java.Lang.Class.FromType(typeof(BluetoothDevice));
            var method = cls.GetMethod("isConnected");
            if (method == null) return false;
            var res = method.Invoke(device);
            return res is Java.Lang.Boolean b && b.BooleanValue();
        }
        catch
        {
            return false;
        }
    }

    private sealed class ProfileServiceListener(
        BluetoothAdapter adapter,
        ProfileType profileType,
        TaskCompletionSource<List<string>> tcs) : Java.Lang.Object, IBluetoothProfileServiceListener
    {
        public void OnServiceConnected(ProfileType profile, IBluetoothProfile? proxy)
        {
            var addrs = new List<string>();
            try
            {
                if (proxy?.ConnectedDevices != null)
                {
                    foreach (var d in proxy.ConnectedDevices)
                    {
                        if (!string.IsNullOrWhiteSpace(d.Address))
                            addrs.Add(d.Address!);
                    }
                }
            }
            catch { }
            finally
            {
                try { if (proxy != null) adapter.CloseProfileProxy(profileType, proxy); } catch { }
                tcs.TrySetResult(addrs);
            }
        }

        public void OnServiceDisconnected(ProfileType profile) => tcs.TrySetResult([]);
    }
}
