using CarPulse.Core.Models;
using CarPulse.Core.Services;
using SQLite;

namespace CarPulse.App.Data;

public sealed class CarPulseDatabase
{
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private SQLiteAsyncConnection? _conn;

    public string DbPath { get; } = Path.Combine(FileSystem.AppDataDirectory, "carpulse.db3");

    private async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        if (_conn != null) return _conn;

        await _initLock.WaitAsync();
        try
        {
            if (_conn != null) return _conn;

            var conn = new SQLiteAsyncConnection(
                DbPath,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

            await conn.CreateTableAsync<VehicleRow>();
            await conn.CreateTableAsync<FuelEntryRow>();
            await conn.CreateTableAsync<ExpenseCategoryRow>();
            await conn.CreateTableAsync<ExpenseEntryRow>();
            await conn.CreateTableAsync<ReminderRow>();
            await conn.CreateTableAsync<TripEntryRow>();
            await conn.CreateTableAsync<VehicleDocumentRow>();
            await conn.CreateTableAsync<VehicleSpecsRow>();
            await conn.CreateTableAsync<TyreLogRow>();
            await conn.CreateTableAsync<PlannerTaskRow>();
            await conn.CreateTableAsync<ChecklistRow>();
            await conn.CreateTableAsync<TripTrackRow>();
            await conn.CreateTableAsync<PrivacyZoneRow>();
            await conn.CreateTableAsync<SavedPlaceRow>();
            await conn.CreateTableAsync<ParkedLocationRow>();

            // Drop removed legacy trips.Title column on upgraded databases.
            try
            {
                var cols = await conn.QueryAsync<TableColInfo>("PRAGMA table_info(trips)");
                if (cols.Any(c => string.Equals(c.name, "Title", StringComparison.OrdinalIgnoreCase)))
                    await conn.ExecuteAsync("ALTER TABLE trips DROP COLUMN Title");
            }
            catch { }

            // Seed default categories once, and ensure newly added built-in categories exist for upgraded installs.
            var existingCatIds = (await conn.Table<ExpenseCategoryRow>().ToListAsync())
                .Select(c => c.Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missingDefaults = ExpenseCategory.CreateDefaults()
                .Where(c => !existingCatIds.Contains(c.Id))
                .Select(ExpenseCategoryRow.FromDomain)
                .ToList();
            if (missingDefaults.Count > 0)
                await conn.InsertAllAsync(missingDefaults);

            // Ensure there is at least one vehicle ready on first launch
            if (await conn.Table<VehicleRow>().CountAsync() == 0)
            {
                var starter = new Vehicle
                {
                    Name = "My Car",
                    Type = VehicleType.Car,
                    PrimaryFuelType = FuelType.Petrol,
                    ColorHex = "#0D9488",
                    InitialOdometerKm = 0
                };
                await conn.InsertAsync(VehicleRow.FromDomain(starter));
            }

            _conn = conn;
            return _conn;
        }
        finally
        {
            _initLock.Release();
        }
    }

    // Vehicles
    public async Task<List<Vehicle>> GetVehiclesAsync(bool includeArchived = false)
    {
        var conn = await GetConnectionAsync();
        var rows = includeArchived
            ? await conn.Table<VehicleRow>().OrderBy(v => v.CreatedAtUtc).ToListAsync()
            : await conn.Table<VehicleRow>().Where(v => !v.IsArchived).OrderBy(v => v.CreatedAtUtc).ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveVehicleAsync(Vehicle vehicle)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(VehicleRow.FromDomain(vehicle));
    }

    public async Task DeleteVehicleAsync(string vehicleId, Action<string?>? deleteManagedFile = null)
    {
        var conn = await GetConnectionAsync();
        if (deleteManagedFile != null)
        {
            var vehicle = await conn.FindAsync<VehicleRow>(vehicleId);
            deleteManagedFile(vehicle?.PhotoPath);
            foreach (var f in await conn.Table<FuelEntryRow>().Where(x => x.VehicleId == vehicleId).ToListAsync())
                deleteManagedFile(f.ReceiptPhotoPath);
            foreach (var e in await conn.Table<ExpenseEntryRow>().Where(x => x.VehicleId == vehicleId).ToListAsync())
                deleteManagedFile(e.ReceiptPhotoPath);
            foreach (var d in await conn.Table<VehicleDocumentRow>().Where(x => x.VehicleId == vehicleId).ToListAsync())
                deleteManagedFile(d.LocalFilePath);
        }

        await conn.ExecuteAsync("DELETE FROM fuel_entries WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM expense_entries WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM reminders WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM trips WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM trip_tracks WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM parked_locations WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM documents WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM vehicle_specs WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM tyre_logs WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM planner_tasks WHERE VehicleId = ?", vehicleId);
        await conn.ExecuteAsync("DELETE FROM checklists WHERE VehicleId = ?", vehicleId);
        await conn.DeleteAsync<VehicleRow>(vehicleId);
    }

    // Fuel Entries
    public async Task<List<FuelEntry>> GetFuelEntriesAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<FuelEntryRow>()
            .Where(e => e.VehicleId == vehicleId)
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.OdometerKm)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<FuelEntry?> GetFuelEntryAsync(string id)
    {
        var conn = await GetConnectionAsync();
        var row = await conn.FindAsync<FuelEntryRow>(id);
        return row?.ToDomain();
    }

    public async Task SaveFuelEntryAsync(FuelEntry entry)
    {
        var conn = await GetConnectionAsync();
        entry.UpdatedAtUtc = DateTime.UtcNow;
        await conn.InsertOrReplaceAsync(FuelEntryRow.FromDomain(entry));
        await RecalculateVehicleFuelAsync(entry.VehicleId);
    }

    public async Task SaveFuelEntriesBulkAsync(IEnumerable<FuelEntry> entries, string vehicleId)
    {
        var list = entries.ToList();
        if (list.Count == 0) return;

        var conn = await GetConnectionAsync();
        var now = DateTime.UtcNow;
        await conn.RunInTransactionAsync(syncConn =>
        {
            foreach (var entry in list)
            {
                entry.VehicleId = vehicleId;
                entry.UpdatedAtUtc = now;
                syncConn.InsertOrReplace(FuelEntryRow.FromDomain(entry));
            }
        });
        await RecalculateVehicleFuelAsync(vehicleId);
    }

    public async Task SaveExpensesBulkAsync(IEnumerable<ExpenseEntry> entries)
    {
        var list = entries.ToList();
        if (list.Count == 0) return;

        var conn = await GetConnectionAsync();
        var now = DateTime.UtcNow;
        await conn.RunInTransactionAsync(syncConn =>
        {
            foreach (var entry in list)
            {
                entry.UpdatedAtUtc = now;
                syncConn.InsertOrReplace(ExpenseEntryRow.FromDomain(entry));
            }
        });
    }

    public async Task DeleteFuelEntryAsync(string id, string vehicleId)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<FuelEntryRow>(id);
        await RecalculateVehicleFuelAsync(vehicleId);
    }

    public async Task RecalculateVehicleFuelAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<FuelEntryRow>().Where(e => e.VehicleId == vehicleId).ToListAsync();
        var byId = rows.ToDictionary(r => r.Id);
        var domain = rows.Select(r => r.ToDomain()).ToList();
        FuelEfficiencyCalculator.Recalculate(domain);

        await conn.RunInTransactionAsync(syncConn =>
        {
            foreach (var entry in domain)
            {
                var orig = byId[entry.Id];
                var changed =
                    orig.ComputedDistanceKm != entry.ComputedDistanceKm ||
                    orig.ComputedSpanDistanceKm != entry.ComputedSpanDistanceKm ||
                    orig.ComputedSpanVolumeLiters != entry.ComputedSpanVolumeLiters ||
                    orig.ComputedSpanCost != entry.ComputedSpanCost ||
                    orig.ComputedKmPerLiter != entry.ComputedKmPerLiter ||
                    orig.ComputedCostPerKm != entry.ComputedCostPerKm ||
                    orig.IsEfficiencyPending != entry.IsEfficiencyPending ||
                    orig.IsChainBreak != entry.IsChainBreak;
                if (changed)
                    syncConn.Update(FuelEntryRow.FromDomain(entry));
            }
        });
    }

    public async Task<List<string>> GetStationSuggestionsAsync(string vehicleId)
    {
        var entries = await GetFuelEntriesAsync(vehicleId);
        return entries
            .Select(e => e.StationName?.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .Cast<string>()
            .ToList();
    }

    // Categories
    public async Task<List<ExpenseCategory>> GetCategoriesAsync(ExpenseGroup? group = null)
    {
        var conn = await GetConnectionAsync();
        var rows = group.HasValue
            ? await conn.Table<ExpenseCategoryRow>().Where(c => c.Group == (int)group.Value).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync()
            : await conn.Table<ExpenseCategoryRow>().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    // Expenses
    public async Task<List<ExpenseEntry>> GetExpensesAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<ExpenseEntryRow>()
            .Where(e => e.VehicleId == vehicleId)
            .OrderByDescending(e => e.OccurredAtUtc)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<ExpenseEntry?> GetExpenseAsync(string id)
    {
        var conn = await GetConnectionAsync();
        var row = await conn.FindAsync<ExpenseEntryRow>(id);
        return row?.ToDomain();
    }

    public async Task SaveExpenseAsync(ExpenseEntry entry)
    {
        var conn = await GetConnectionAsync();
        entry.UpdatedAtUtc = DateTime.UtcNow;
        await conn.InsertOrReplaceAsync(ExpenseEntryRow.FromDomain(entry));
    }

    public async Task DeleteExpenseAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<ExpenseEntryRow>(id);
    }

    public async Task<List<string>> GetVendorSuggestionsAsync(string vehicleId)
    {
        var items = await GetExpensesAsync(vehicleId);
        return items
            .Select(e => e.VendorName?.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .Cast<string>()
            .ToList();
    }

    // Reminders
    public async Task<List<Reminder>> GetRemindersAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<ReminderRow>()
            .Where(r => r.VehicleId == vehicleId)
            .OrderBy(r => r.CreatedAtUtc)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveReminderAsync(Reminder reminder)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(ReminderRow.FromDomain(reminder));
    }

    public async Task DeleteReminderAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<ReminderRow>(id);
    }

    // Trips (100% offline manual + timer log)
    public async Task<List<TripEntry>> GetTripsAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<TripEntryRow>()
            .Where(t => t.VehicleId == vehicleId)
            .OrderByDescending(t => t.StartedAtUtc)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveTripAsync(TripEntry trip)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(TripEntryRow.FromDomain(trip));
    }

    public async Task DeleteTripAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<TripEntryRow>(id);
        await conn.DeleteAsync<TripTrackRow>(id);
    }

    public async Task<List<TripEntry>> GetAllTripsAsync()
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<TripEntryRow>().OrderByDescending(t => t.StartedAtUtc).ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<List<TripPoint>> GetTripTrackAsync(string tripId)
    {
        var conn = await GetConnectionAsync();
        var row = await conn.FindAsync<TripTrackRow>(tripId);
        if (row == null || string.IsNullOrWhiteSpace(row.PointsJson)) return [];
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<TripPoint>>(row.PointsJson) ?? [];
        }
        catch { return []; }
    }

    public async Task SaveTripTrackAsync(string tripId, string vehicleId, IReadOnlyList<TripPoint> points)
    {
        var conn = await GetConnectionAsync();
        var json = System.Text.Json.JsonSerializer.Serialize(points);
        await conn.InsertOrReplaceAsync(new TripTrackRow
        {
            TripId = tripId,
            VehicleId = vehicleId,
            PointsJson = json
        });
    }

    public async Task<List<TripTrackRow>> GetTripTracksForVehicleAsync(string? vehicleId)
    {
        var conn = await GetConnectionAsync();
        if (string.IsNullOrWhiteSpace(vehicleId))
            return await conn.Table<TripTrackRow>().ToListAsync();
        return await conn.Table<TripTrackRow>().Where(t => t.VehicleId == vehicleId).ToListAsync();
    }

    // Privacy Zones
    public async Task<List<PrivacyZone>> GetPrivacyZonesAsync()
    {
        var conn = await GetConnectionAsync();
        return (await conn.Table<PrivacyZoneRow>().ToListAsync()).Select(r => r.ToDomain()).ToList();
    }

    public async Task SavePrivacyZoneAsync(PrivacyZone zone)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(PrivacyZoneRow.FromDomain(zone));
    }

    public async Task DeletePrivacyZoneAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<PrivacyZoneRow>(id);
    }

    // Saved Places
    public async Task<List<SavedPlace>> GetSavedPlacesAsync()
    {
        var conn = await GetConnectionAsync();
        return (await conn.Table<SavedPlaceRow>().ToListAsync()).Select(r => r.ToDomain()).ToList();
    }

    public async Task SavePlaceAsync(SavedPlace place)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(SavedPlaceRow.FromDomain(place));
    }

    public async Task DeleteSavedPlaceAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<SavedPlaceRow>(id);
    }

    // Parked Locations
    public async Task<ParkedLocation?> GetParkedLocationAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var row = await conn.FindAsync<ParkedLocationRow>(vehicleId);
        return row?.ToDomain();
    }

    public async Task<List<ParkedLocation>> GetAllParkedLocationsAsync()
    {
        var conn = await GetConnectionAsync();
        return (await conn.Table<ParkedLocationRow>().OrderByDescending(p => p.ParkedAtUtc).ToListAsync())
            .Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveParkedLocationAsync(ParkedLocation loc)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(ParkedLocationRow.FromDomain(loc));
    }

    // Document Vault
    public async Task<List<VehicleDocument>> GetDocumentsAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<VehicleDocumentRow>()
            .Where(d => d.VehicleId == vehicleId)
            .OrderByDescending(d => d.CreatedAtUtc)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveDocumentAsync(VehicleDocument doc)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(VehicleDocumentRow.FromDomain(doc));
    }

    public async Task DeleteDocumentAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<VehicleDocumentRow>(id);
    }

    // Vehicle Specs / Glovebox Cheat Sheet
    public async Task<VehicleSpecs> GetSpecsAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var row = await conn.FindAsync<VehicleSpecsRow>(vehicleId);
        return row?.ToDomain() ?? new VehicleSpecs { VehicleId = vehicleId };
    }

    public async Task SaveSpecsAsync(VehicleSpecs specs)
    {
        var conn = await GetConnectionAsync();
        specs.UpdatedAtUtc = DateTime.UtcNow;
        await conn.InsertOrReplaceAsync(VehicleSpecsRow.FromDomain(specs));
    }

    // Tyre Logs
    public async Task<List<TyreLog>> GetTyreLogsAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<TyreLogRow>()
            .Where(t => t.VehicleId == vehicleId)
            .OrderByDescending(t => t.OccurredAtUtc)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveTyreLogAsync(TyreLog log)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(TyreLogRow.FromDomain(log));
    }

    public async Task DeleteTyreLogAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<TyreLogRow>(id);
    }

    // Planner Tasks
    public async Task<List<PlannerTask>> GetPlannerTasksAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<PlannerTaskRow>()
            .Where(t => t.VehicleId == vehicleId)
            .OrderBy(t => t.Status)
            .ThenByDescending(t => t.Priority)
            .ThenByDescending(t => t.CreatedAtUtc)
            .ToListAsync();
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SavePlannerTaskAsync(PlannerTask task)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(PlannerTaskRow.FromDomain(task));
    }

    public async Task DeletePlannerTaskAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<PlannerTaskRow>(id);
    }

    // Checklists
    public async Task<List<Checklist>> GetChecklistsAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var rows = await conn.Table<ChecklistRow>()
            .Where(c => c.VehicleId == vehicleId)
            .OrderBy(c => c.CreatedAtUtc)
            .ToListAsync();
        if (rows.Count == 0)
        {
            var defaults = ChecklistDefaults.CreateForVehicle(vehicleId);
            await conn.InsertAllAsync(defaults.Select(ChecklistRow.FromDomain));
            return defaults;
        }
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task SaveChecklistAsync(Checklist checklist)
    {
        var conn = await GetConnectionAsync();
        await conn.InsertOrReplaceAsync(ChecklistRow.FromDomain(checklist));
    }

    public async Task DeleteChecklistAsync(string id)
    {
        var conn = await GetConnectionAsync();
        await conn.DeleteAsync<ChecklistRow>(id);
    }

    public async Task RestoreDefaultChecklistsAsync(string vehicleId)
    {
        var conn = await GetConnectionAsync();
        var existing = (await conn.Table<ChecklistRow>().Where(c => c.VehicleId == vehicleId).ToListAsync())
            .Select(c => c.Title.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toAdd = ChecklistDefaults.CreateForVehicle(vehicleId)
            .Where(c => !existing.Contains(c.Title.Trim()))
            .Select(ChecklistRow.FromDomain)
            .ToList();
        if (toAdd.Count > 0)
            await conn.InsertAllAsync(toAdd);
    }

    // Latest Odometer across fuel + expenses + trips + vehicle baseline (lightweight SQL MAX)
    public async Task<double> GetLatestOdometerKmAsync(Vehicle vehicle)
    {
        var conn = await GetConnectionAsync();
        var maxFuel = await conn.ExecuteScalarAsync<double?>("SELECT MAX(OdometerKm) FROM fuel_entries WHERE VehicleId = ?", vehicle.Id) ?? 0;
        var maxExp = await conn.ExecuteScalarAsync<double?>("SELECT MAX(OdometerKm) FROM expense_entries WHERE VehicleId = ? AND OdometerKm IS NOT NULL", vehicle.Id) ?? 0;
        var maxTrip = await conn.ExecuteScalarAsync<double?>("SELECT MAX(EndOdometerKm) FROM trips WHERE VehicleId = ? AND EndOdometerKm IS NOT NULL", vehicle.Id) ?? 0;
        return Math.Max(vehicle.InitialOdometerKm, Math.Max(maxFuel, Math.Max(maxExp, maxTrip)));
    }

    // Full backup / restore
    public async Task<CarPulseBackup> ExportBackupAsync(AppSettings settings)
    {
        var conn = await GetConnectionAsync();
        return new CarPulseBackup
        {
            SchemaVersion = 3,
            ExportedAtUtc = DateTime.UtcNow,
            Settings = settings,
            Vehicles = (await conn.Table<VehicleRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            Categories = (await conn.Table<ExpenseCategoryRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            FuelEntries = (await conn.Table<FuelEntryRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            ExpenseEntries = (await conn.Table<ExpenseEntryRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            Reminders = (await conn.Table<ReminderRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            Trips = (await conn.Table<TripEntryRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            Documents = (await conn.Table<VehicleDocumentRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            Specs = (await conn.Table<VehicleSpecsRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            TyreLogs = (await conn.Table<TyreLogRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            PlannerTasks = (await conn.Table<PlannerTaskRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            Checklists = (await conn.Table<ChecklistRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            PrivacyZones = (await conn.Table<PrivacyZoneRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            SavedPlaces = (await conn.Table<SavedPlaceRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            ParkedLocations = (await conn.Table<ParkedLocationRow>().ToListAsync()).Select(r => r.ToDomain()).ToList(),
            TripTracks = (await conn.Table<TripTrackRow>().ToListAsync()).Select(r =>
            {
                List<TripPoint> pts;
                try { pts = System.Text.Json.JsonSerializer.Deserialize<List<TripPoint>>(r.PointsJson) ?? []; }
                catch { pts = []; }
                return new TripTrackBackup { TripId = r.TripId, Points = pts };
            }).ToList()
        };
    }

    public async Task RestoreBackupAsync(CarPulseBackup backup)
    {
        if (backup.Vehicles.Count == 0)
            throw new InvalidDataException("Backup file contains no vehicles.");

        var conn = await GetConnectionAsync();
        await conn.RunInTransactionAsync(syncConn =>
        {
            syncConn.DeleteAll<FuelEntryRow>();
            syncConn.DeleteAll<ExpenseEntryRow>();
            syncConn.DeleteAll<ReminderRow>();
            syncConn.DeleteAll<TripEntryRow>();
            syncConn.DeleteAll<TripTrackRow>();
            syncConn.DeleteAll<PrivacyZoneRow>();
            syncConn.DeleteAll<SavedPlaceRow>();
            syncConn.DeleteAll<ParkedLocationRow>();
            syncConn.DeleteAll<VehicleDocumentRow>();
            syncConn.DeleteAll<VehicleSpecsRow>();
            syncConn.DeleteAll<TyreLogRow>();
            syncConn.DeleteAll<PlannerTaskRow>();
            syncConn.DeleteAll<ChecklistRow>();
            syncConn.DeleteAll<VehicleRow>();
            syncConn.DeleteAll<ExpenseCategoryRow>();

            var cats = backup.Categories.Count > 0 ? backup.Categories : ExpenseCategory.CreateDefaults();
            syncConn.InsertAll(cats.Select(ExpenseCategoryRow.FromDomain));
            syncConn.InsertAll(backup.Vehicles.Select(VehicleRow.FromDomain));
            syncConn.InsertAll(backup.ExpenseEntries.Select(ExpenseEntryRow.FromDomain));
            syncConn.InsertAll(backup.Reminders.Select(ReminderRow.FromDomain));
            if (backup.Trips.Count > 0)
                syncConn.InsertAll(backup.Trips.Select(TripEntryRow.FromDomain));
            var tripVehicleMap = backup.Trips.ToDictionary(t => t.Id, t => t.VehicleId, StringComparer.OrdinalIgnoreCase);
            if (backup.TripTracks.Count > 0)
            {
                syncConn.InsertAll(backup.TripTracks.Select(tr => new TripTrackRow
                {
                    TripId = tr.TripId,
                    VehicleId = tripVehicleMap.GetValueOrDefault(tr.TripId, string.Empty),
                    PointsJson = System.Text.Json.JsonSerializer.Serialize(tr.Points ?? [])
                }));
            }
            if (backup.PrivacyZones.Count > 0)
                syncConn.InsertAll(backup.PrivacyZones.Select(PrivacyZoneRow.FromDomain));
            if (backup.SavedPlaces.Count > 0)
                syncConn.InsertAll(backup.SavedPlaces.Select(SavedPlaceRow.FromDomain));
            if (backup.ParkedLocations.Count > 0)
                syncConn.InsertAll(backup.ParkedLocations.Select(ParkedLocationRow.FromDomain));
            if (backup.Documents.Count > 0)
                syncConn.InsertAll(backup.Documents.Select(VehicleDocumentRow.FromDomain));
            if (backup.Specs.Count > 0)
                syncConn.InsertAll(backup.Specs.Select(VehicleSpecsRow.FromDomain));
            if (backup.TyreLogs.Count > 0)
                syncConn.InsertAll(backup.TyreLogs.Select(TyreLogRow.FromDomain));
            if (backup.PlannerTasks.Count > 0)
                syncConn.InsertAll(backup.PlannerTasks.Select(PlannerTaskRow.FromDomain));
            if (backup.Checklists.Count > 0)
                syncConn.InsertAll(backup.Checklists.Select(ChecklistRow.FromDomain));

            foreach (var group in backup.FuelEntries.GroupBy(f => f.VehicleId))
            {
                var vf = group.ToList();
                FuelEfficiencyCalculator.Recalculate(vf);
                syncConn.InsertAll(vf.Select(FuelEntryRow.FromDomain));
            }
        });
    }

    private sealed class TableColInfo
    {
        public string name { get; set; } = string.Empty;
    }
}
