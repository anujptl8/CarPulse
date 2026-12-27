using System.Text.Json;
using System.Text.Json.Serialization;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public enum BackupSection
{
    Garage,
    Refuels,
    Expenses,
    Trips,
    Reminders,
    Planner,
    Tyres,
    Documents,
    Places,
    Settings
}

public enum BackupRestoreMode
{
    MergeSelected,
    ReplaceSelected,
    ReplaceAll
}

public sealed record BackupSectionInfo(
    BackupSection Section,
    string Key,
    string DisplayName,
    string Description,
    bool SupportsVehicleScope,
    bool MayIncludeFiles,
    string AccentHex);

public static class BackupSectionCatalog
{
    public static readonly IReadOnlyList<BackupSectionInfo> All =
    [
        new(BackupSection.Garage, "garage", "Garage & Specs", "Vehicles, Bluetooth rules, specs, and vehicle photos", true, true, "#0D9488"),
        new(BackupSection.Refuels, "refuels", "Refuels", "Fuel fill-ups, prices, stations, and receipt photos", true, true, "#10B981"),
        new(BackupSection.Expenses, "expenses", "Service, Parts & Mods", "Service records, parts, upgrades, and categories", true, true, "#38BDF8"),
        new(BackupSection.Trips, "trips", "Trips & GPS Tracks", "Recorded drives, route maps, and parked locations", true, false, "#6366F1"),
        new(BackupSection.Reminders, "reminders", "Reminders", "Odometer and date-based maintenance reminders", true, false, "#F59E0B"),
        new(BackupSection.Planner, "planner", "Planner & Checklists", "To-do board tasks and pre-trip checklists", true, false, "#A78BFA"),
        new(BackupSection.Tyres, "tyres", "Tyre Logs", "Pressure checks, tread depth, and rotations", true, false, "#EC4899"),
        new(BackupSection.Documents, "documents", "Documents Vault", "RC, Insurance, PUC metadata, and attached files", true, true, "#06B6D4"),
        new(BackupSection.Places, "places", "Saved Places & Privacy Zones", "Named landmarks and hidden privacy areas", false, false, "#84CC16"),
        new(BackupSection.Settings, "settings", "App Settings", "Units, currency, theme, reminders, and trip rules", false, false, "#94A3B8")
    ];

    public static readonly IReadOnlyList<BackupSectionInfo> DataSections =
        All.Where(x => x.Section != BackupSection.Settings).ToList();

    public static BackupSectionInfo Get(BackupSection section) =>
        All.First(x => x.Section == section);

    public static bool TryParseKey(string? key, out BackupSection section)
    {
        var match = All.FirstOrDefault(x => string.Equals(x.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            section = match.Section;
            return true;
        }
        section = default;
        return false;
    }

    public static int GetCount(CarPulseBackup backup, BackupSection section) => section switch
    {
        BackupSection.Garage => backup.Vehicles.Count + backup.Specs.Count,
        BackupSection.Refuels => backup.FuelEntries.Count,
        BackupSection.Expenses => backup.ExpenseEntries.Count,
        BackupSection.Trips => backup.Trips.Count,
        BackupSection.Reminders => backup.Reminders.Count,
        BackupSection.Planner => backup.PlannerTasks.Count + backup.Checklists.Count,
        BackupSection.Tyres => backup.TyreLogs.Count,
        BackupSection.Documents => backup.Documents.Count,
        BackupSection.Places => backup.SavedPlaces.Count + backup.PrivacyZones.Count,
        BackupSection.Settings => backup.Settings != null ? 1 : 0,
        _ => 0
    };

    public static string GetDetailText(CarPulseBackup backup, BackupSection section) => section switch
    {
        BackupSection.Garage => $"{backup.Vehicles.Count} vehicle(s), {backup.Specs.Count} spec sheet(s)",
        BackupSection.Refuels => $"{backup.FuelEntries.Count} refuel(s)",
        BackupSection.Expenses => $"{backup.ExpenseEntries.Count} record(s), {backup.Categories.Count} category(ies)",
        BackupSection.Trips => $"{backup.Trips.Count} trip(s), {backup.TripTracks.Count} GPS track(s)",
        BackupSection.Reminders => $"{backup.Reminders.Count} reminder(s)",
        BackupSection.Planner => $"{backup.PlannerTasks.Count} task(s), {backup.Checklists.Count} checklist(s)",
        BackupSection.Tyres => $"{backup.TyreLogs.Count} tyre log(s)",
        BackupSection.Documents => $"{backup.Documents.Count} document(s)",
        BackupSection.Places => $"{backup.SavedPlaces.Count} saved place(s), {backup.PrivacyZones.Count} privacy zone(s)",
        BackupSection.Settings => "App preferences & units",
        _ => string.Empty
    };
}

public sealed class BackupEmbeddedFile
{
    public string ArchivePath { get; set; } = string.Empty;
    public string Bucket { get; set; } = string.Empty; // "attachments" or "vault"
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;
}

public sealed class CarPulseBackup
{
    public const int CurrentSchemaVersion = 4;
    public const string AttachTokenPrefix = "__CP_ATTACH__/";
    public const string VaultTokenPrefix = "__CP_VAULT__/";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string BackupKind { get; set; } = "full";
    public List<string> IncludedSections { get; set; } = [];
    public string AppVersion { get; set; } = string.Empty;
    public string? VehicleFilterId { get; set; }
    public string? VehicleFilterName { get; set; }
    public bool IncludesFiles { get; set; }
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
    public List<BackupEmbeddedFile> EmbeddedFiles { get; set; } = [];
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

        backup.BackupKind = string.IsNullOrWhiteSpace(backup.BackupKind) ? "full" : backup.BackupKind.Trim().ToLowerInvariant();
        backup.IncludedSections ??= [];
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
        backup.EmbeddedFiles ??= [];
        return backup;
    }

    public static CarPulseBackup Clone(CarPulseBackup source) => Deserialize(Serialize(source));

    public static bool IsCompleteBackup(CarPulseBackup backup) =>
        string.Equals(backup.BackupKind, "full", StringComparison.OrdinalIgnoreCase);

    public static List<BackupSection> ResolveIncludedSections(CarPulseBackup backup)
    {
        if (backup.IncludedSections.Count > 0)
        {
            var resolved = new List<BackupSection>();
            foreach (var key in backup.IncludedSections)
            {
                if (BackupSectionCatalog.TryParseKey(key, out var sec) && !resolved.Contains(sec))
                    resolved.Add(sec);
            }
            if (resolved.Count > 0) return resolved;
        }

        if (BackupSectionCatalog.TryParseKey(backup.BackupKind, out var single))
            return [single];

        // Legacy v1-v3 backups had no IncludedSections list and always represented a full backup.
        return BackupSectionCatalog.All.Select(x => x.Section).ToList();
    }

    public static CarPulseBackup CreateScoped(
        CarPulseBackup full,
        IEnumerable<BackupSection> sections,
        string? vehicleFilterId = null,
        string? vehicleFilterName = null,
        string? appVersion = null)
    {
        var sectionSet = sections.Distinct().ToHashSet();
        var isFull = sectionSet.Count == BackupSectionCatalog.All.Count && string.IsNullOrWhiteSpace(vehicleFilterId);
        var scoped = new CarPulseBackup
        {
            SchemaVersion = CarPulseBackup.CurrentSchemaVersion,
            BackupKind = isFull
                ? "full"
                : sectionSet.Count == 1
                    ? BackupSectionCatalog.Get(sectionSet.First()).Key
                    : "partial",
            IncludedSections = sectionSet.Select(s => BackupSectionCatalog.Get(s).Key).ToList(),
            AppVersion = string.IsNullOrWhiteSpace(appVersion) ? full.AppVersion : appVersion.Trim(),
            VehicleFilterId = string.IsNullOrWhiteSpace(vehicleFilterId) ? null : vehicleFilterId,
            VehicleFilterName = string.IsNullOrWhiteSpace(vehicleFilterName) ? null : vehicleFilterName,
            ExportedAtUtc = DateTime.UtcNow,
            Settings = sectionSet.Contains(BackupSection.Settings)
                ? CloneSettings(full.Settings)
                : new AppSettings()
        };

        bool MatchesVehicle(string? vid) =>
            string.IsNullOrWhiteSpace(vehicleFilterId) ||
            string.Equals(vid, vehicleFilterId, StringComparison.OrdinalIgnoreCase);

        if (sectionSet.Contains(BackupSection.Garage))
        {
            scoped.Vehicles = full.Vehicles.Where(v => MatchesVehicle(v.Id)).ToList();
            scoped.Specs = full.Specs.Where(s => MatchesVehicle(s.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Refuels))
        {
            scoped.FuelEntries = full.FuelEntries.Where(f => MatchesVehicle(f.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Expenses))
        {
            scoped.Categories = full.Categories.ToList();
            scoped.ExpenseEntries = full.ExpenseEntries.Where(e => MatchesVehicle(e.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Trips))
        {
            scoped.Trips = full.Trips.Where(t => MatchesVehicle(t.VehicleId)).ToList();
            var tripIds = scoped.Trips.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            scoped.TripTracks = full.TripTracks.Where(tr => tripIds.Contains(tr.TripId)).ToList();
            scoped.ParkedLocations = full.ParkedLocations.Where(p => MatchesVehicle(p.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Reminders))
        {
            scoped.Reminders = full.Reminders.Where(r => MatchesVehicle(r.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Planner))
        {
            scoped.PlannerTasks = full.PlannerTasks.Where(p => MatchesVehicle(p.VehicleId)).ToList();
            scoped.Checklists = full.Checklists.Where(c => MatchesVehicle(c.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Tyres))
        {
            scoped.TyreLogs = full.TyreLogs.Where(t => MatchesVehicle(t.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Documents))
        {
            scoped.Documents = full.Documents.Where(d => MatchesVehicle(d.VehicleId)).ToList();
        }
        if (sectionSet.Contains(BackupSection.Places))
        {
            scoped.SavedPlaces = full.SavedPlaces.ToList();
            scoped.PrivacyZones = full.PrivacyZones.ToList();
        }

        // Round-trip through JSON to detach all nested object references from the caller's instance.
        return Clone(scoped);
    }

    public static string BuildBackupFileName(string kind, DateTime localNow, bool asZip, string? vehicleTag = null)
    {
        var safeKind = string.IsNullOrWhiteSpace(kind) ? "backup" : kind.Trim().ToLowerInvariant();
        var cleanTag = string.IsNullOrWhiteSpace(vehicleTag)
            ? string.Empty
            : "_" + new string(vehicleTag.Trim().ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').Take(16).ToArray()).Trim('-');
        var ext = asZip ? ".zip" : ".json";
        return $"carpulse_{safeKind}{cleanTag}_{localNow:yyyyMMdd_HHmmss}{ext}";
    }

    private static AppSettings CloneSettings(AppSettings s) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, Options), Options) ?? new AppSettings();
}
