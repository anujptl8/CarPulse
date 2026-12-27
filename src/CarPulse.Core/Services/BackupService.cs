using System.Text.Json;
using System.Text.Json.Serialization;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed class CarPulseBackup
{
    public int SchemaVersion { get; set; } = 3;
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public AppSettings Settings { get; set; } = new();
    public List<Vehicle> Vehicles { get; set; } = [];
    public List<ExpenseCategory> Categories { get; set; } = [];
    public List<FuelEntry> FuelEntries { get; set; } = [];
    public List<ExpenseEntry> ExpenseEntries { get; set; } = [];
    public List<Reminder> Reminders { get; set; } = [];
    public List<TripEntry> Trips { get; set; } = [];
    public List<VehicleDocument> Documents { get; set; } = [];
    public List<VehicleSpecs> Specs { get; set; } = [];
    public List<TyreLog> TyreLogs { get; set; } = [];
    public List<PlannerTask> PlannerTasks { get; set; } = [];
    public List<Checklist> Checklists { get; set; } = [];
    public List<PrivacyZone> PrivacyZones { get; set; } = [];
    public List<SavedPlace> SavedPlaces { get; set; } = [];
    public List<ParkedLocation> ParkedLocations { get; set; } = [];
    public List<TripTrackBackup> TripTracks { get; set; } = [];
}

public static class BackupService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(CarPulseBackup backup) =>
        JsonSerializer.Serialize(backup, Options);

    public static CarPulseBackup Deserialize(string json)
    {
        var backup = JsonSerializer.Deserialize<CarPulseBackup>(json, Options)
                     ?? throw new InvalidDataException("Backup file is empty or invalid JSON.");
        if (backup.SchemaVersion < 1)
            throw new InvalidDataException($"Unsupported backup schema version: {backup.SchemaVersion}.");

        backup.Settings ??= new AppSettings();
        backup.Vehicles ??= [];
        backup.Categories ??= [];
        backup.FuelEntries ??= [];
        backup.ExpenseEntries ??= [];
        backup.Reminders ??= [];
        backup.Trips ??= [];
        backup.Documents ??= [];
        backup.Specs ??= [];
        backup.TyreLogs ??= [];
        backup.PlannerTasks ??= [];
        backup.Checklists ??= [];
        backup.PrivacyZones ??= [];
        backup.SavedPlaces ??= [];
        backup.ParkedLocations ??= [];
        backup.TripTracks ??= [];
        return backup;
    }
}
