using System.Text.Json;
using CarPulse.Core.Models;

namespace CarPulse.App.Platforms.Android;

public sealed class WatchedBtVehicle
{
    public string VehicleId { get; set; } = string.Empty;
    public string VehicleName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public int StandstillMinutes { get; set; } = 15;
}

/// <summary>
/// Fast Preferences-backed cache of Bluetooth auto-record vehicles, manual-stop guard,
/// and a tiny ring buffer of recent auto-start diagnostic events so background receivers
/// and CompanionDeviceService never need a cold SQLite open on wake.
/// </summary>
public static class AutoStartPreferences
{
    private const string KeyWatchList = "cp_bt_watch_vehicles_json";
    private const string KeyManualStopAddr = "cp_bt_manual_stop_addr";
    private const string KeyLogJson = "cp_bt_autostart_log_json";
    private const string KeyBgPrompted = "cp_bt_bg_prompted";
    private const int MaxLogEntries = 15;
    private static readonly object LogLock = new();

    public static bool HasPromptedBackgroundSetup
    {
        get => Preferences.Default.Get(KeyBgPrompted, false);
        set => Preferences.Default.Set(KeyBgPrompted, value);
    }

    public static void SaveWatchedVehicles(IEnumerable<Vehicle> vehicles)
    {
        var list = vehicles
            .Where(v => !v.IsArchived && v.AutoRecordOnBluetooth && !string.IsNullOrWhiteSpace(v.BluetoothDeviceAddress))
            .Select(v => new WatchedBtVehicle
            {
                VehicleId = v.Id,
                VehicleName = v.Name,
                Address = v.BluetoothDeviceAddress.Trim().ToUpperInvariant(),
                StandstillMinutes = v.AutoStopStandstillMinutes > 0 ? v.AutoStopStandstillMinutes : 15
            })
            .ToList();
        Preferences.Default.Set(KeyWatchList, JsonSerializer.Serialize(list));
    }

    public static List<WatchedBtVehicle> GetWatchedVehicles()
    {
        try
        {
            var json = Preferences.Default.Get(KeyWatchList, string.Empty);
            if (string.IsNullOrWhiteSpace(json)) return [];
            return JsonSerializer.Deserialize<List<WatchedBtVehicle>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static WatchedBtVehicle? FindByAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        return GetWatchedVehicles().FirstOrDefault(v =>
            string.Equals(v.Address, address.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static void SetManualStopForVehicle(string? vehicleId)
    {
        if (string.IsNullOrWhiteSpace(vehicleId)) return;
        var match = GetWatchedVehicles().FirstOrDefault(v =>
            string.Equals(v.VehicleId, vehicleId, StringComparison.OrdinalIgnoreCase));
        if (match != null)
            Preferences.Default.Set(KeyManualStopAddr, match.Address);
    }

    public static void ClearManualStopForAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return;
        var current = Preferences.Default.Get(KeyManualStopAddr, string.Empty);
        if (string.Equals(current, address.Trim(), StringComparison.OrdinalIgnoreCase))
            Preferences.Default.Remove(KeyManualStopAddr);
    }

    public static bool IsManuallyStoppedForAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        var current = Preferences.Default.Get(KeyManualStopAddr, string.Empty);
        return string.Equals(current, address.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static void LogEvent(string message)
    {
        lock (LogLock)
        {
            try
            {
                var list = GetRecentEvents();
                list.Insert(0, $"{DateTime.Now:dd MMM HH:mm:ss} · {message}");
                if (list.Count > MaxLogEntries)
                    list = list.Take(MaxLogEntries).ToList();
                Preferences.Default.Set(KeyLogJson, JsonSerializer.Serialize(list));
            }
            catch { }
        }
    }

    public static List<string> GetRecentEvents()
    {
        try
        {
            var json = Preferences.Default.Get(KeyLogJson, string.Empty);
            if (string.IsNullOrWhiteSpace(json)) return [];
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void ClearEvents()
    {
        lock (LogLock)
        {
            Preferences.Default.Remove(KeyLogJson);
        }
    }
}
