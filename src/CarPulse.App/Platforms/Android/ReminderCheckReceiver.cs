using Android.Content;
using CarPulse.App.Data;
using CarPulse.Core.Models;
using CarPulse.Core.Services;
using SQLite;

namespace CarPulse.App.Platforms.Android;

[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class ReminderCheckReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null) return;
        if (!Preferences.Default.Get(SettingsStore.KeyNotifications, false)) return;

        var pendingResult = GoAsync();
        _ = Task.Run(() =>
        {
            try
            {
                var (count, title, body) = EvaluateLiveFromSqlite();
                if (count > 0 && !string.IsNullOrWhiteSpace(body))
                {
                    Preferences.Default.Set(LocalNotificationService.PrefSummaryTitle, title);
                    Preferences.Default.Set(LocalNotificationService.PrefSummaryBody, body);
                    LocalNotificationService.Post(context, title, body);
                    return;
                }

                // Fallback to cached snapshot only if live query returned nothing due to error; otherwise clear stale text.
                Preferences.Default.Set(LocalNotificationService.PrefSummaryTitle, string.Empty);
                Preferences.Default.Set(LocalNotificationService.PrefSummaryBody, string.Empty);
                Preferences.Default.Set(LocalNotificationService.PrefSummaryDigest, string.Empty);
            }
            catch
            {
                var cachedBody = Preferences.Default.Get(LocalNotificationService.PrefSummaryBody, string.Empty);
                if (!string.IsNullOrWhiteSpace(cachedBody))
                {
                    var cachedTitle = Preferences.Default.Get(LocalNotificationService.PrefSummaryTitle, "Car Pulse Reminder");
                    LocalNotificationService.Post(context, cachedTitle, cachedBody);
                }
            }
            finally
            {
                pendingResult?.Finish();
            }
        });
    }

    private static (int Count, string Title, string Body) EvaluateLiveFromSqlite()
    {
        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "carpulse.db3");
        if (!File.Exists(dbPath)) return (0, string.Empty, string.Empty);

        using var conn = new SQLiteConnection(dbPath, SQLiteOpenFlags.ReadOnly);
        var vehicles = conn.Table<VehicleRow>().Where(v => !v.IsArchived).ToList();
        if (vehicles.Count == 0) return (0, string.Empty, string.Empty);

        var distUnit = (DistanceUnit)Preferences.Default.Get(SettingsStore.KeyDistUnit, (int)DistanceUnit.Kilometers);
        var dueDays = Preferences.Default.Get(SettingsStore.KeyRemDays, 14);
        var dueKm = Preferences.Default.Get(SettingsStore.KeyRemKm, 500.0);
        var multiVehicle = vehicles.Count > 1;
        var nowUtc = DateTime.UtcNow;

        var urgent = new List<(string Label, EvaluatedReminder Eval)>();
        foreach (var vehicleRow in vehicles)
        {
            var maxFuel = conn.ExecuteScalar<double?>("SELECT MAX(OdometerKm) FROM fuel_entries WHERE VehicleId = ?", vehicleRow.Id) ?? 0;
            var maxExp = conn.ExecuteScalar<double?>("SELECT MAX(OdometerKm) FROM expense_entries WHERE VehicleId = ? AND OdometerKm IS NOT NULL", vehicleRow.Id) ?? 0;
            var maxTrip = conn.ExecuteScalar<double?>("SELECT MAX(EndOdometerKm) FROM trips WHERE VehicleId = ? AND EndOdometerKm IS NOT NULL", vehicleRow.Id) ?? 0;
            var currentOdo = Math.Max(vehicleRow.InitialOdometerKm, Math.Max(maxFuel, Math.Max(maxExp, maxTrip)));

            var reminders = conn.Table<ReminderRow>()
                .Where(r => r.VehicleId == vehicleRow.Id && r.IsEnabled && !r.IsCompleted)
                .ToList()
                .Select(r => r.ToDomain())
                .ToList();
            if (reminders.Count == 0) continue;

            var fuelSamples = conn.Table<FuelEntryRow>()
                .Where(f => f.VehicleId == vehicleRow.Id)
                .ToList()
                .Select(f => f.ToDomain());
            var expSamples = conn.Table<ExpenseEntryRow>()
                .Where(e => e.VehicleId == vehicleRow.Id && e.OdometerKm != null)
                .ToList()
                .Select(e => e.ToDomain());
            var tripSamples = conn.Table<TripEntryRow>()
                .Where(t => t.VehicleId == vehicleRow.Id && t.EndOdometerKm != null)
                .ToList()
                .Select(t => t.ToDomain());
            var avgDailyKm = ReminderEvaluator.ComputeAverageDailyKm(fuelSamples, expSamples, tripSamples, nowUtc);

            foreach (var eval in ReminderEvaluator.EvaluateAll(reminders, currentOdo, nowUtc, distUnit, dueKm, dueDays, avgDailyKm))
            {
                if (eval.Status == ReminderStatus.Ok) continue;
                var label = multiVehicle ? $"{vehicleRow.Name}: {eval.Reminder.Title}" : eval.Reminder.Title;
                urgent.Add((label, eval));
            }
        }

        if (urgent.Count == 0) return (0, string.Empty, string.Empty);

        var ordered = urgent
            .OrderByDescending(u => u.Eval.Status)
            .ThenByDescending(u => u.Eval.EffectiveProgress)
            .ThenBy(u => u.Eval.EffectiveDueDateUtc ?? DateTime.MaxValue)
            .ToList();

        var title = ordered.Count == 1 ? "1 Car Pulse Reminder Due" : $"{ordered.Count} Car Pulse Reminders Due";
        var body = string.Join(" · ", ordered.Take(3).Select(u => $"{u.Label} ({u.Eval.StatusText})"));
        return (ordered.Count, title, body);
    }
}
