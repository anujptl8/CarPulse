using System.IO.Compression;
using System.Text;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class BackupTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"cp_backup_test_{Guid.NewGuid():N}");

    public BackupTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    private static CarPulseBackup CreateSampleFullBackup(string photoPath = "", string vaultPath = "") => new()
    {
        SchemaVersion = CarPulseBackup.CurrentSchemaVersion,
        BackupKind = "full",
        IncludedSections = BackupSectionCatalog.All.Select(s => s.Key).ToList(),
        AppVersion = "3.9.0",
        Settings = new AppSettings { OwnerName = "Anuj", CurrencySymbol = "₹" },
        Vehicles =
        [
            new Vehicle { Id = "v1", Name = "Brezza", PhotoPath = photoPath },
            new Vehicle { Id = "v2", Name = "Alto" }
        ],
        Specs =
        [
            new VehicleSpecs { VehicleId = "v1", TyreSize = "215/60 R16" },
            new VehicleSpecs { VehicleId = "v2", TyreSize = "145/80 R12" }
        ],
        Categories = ExpenseCategory.CreateDefaults(),
        FuelEntries =
        [
            new FuelEntry { Id = "f1", VehicleId = "v1", OdometerKm = 1000, VolumeLiters = 30, TotalCost = 2700, ReceiptPhotoPath = photoPath },
            new FuelEntry { Id = "f2", VehicleId = "v2", OdometerKm = 500, VolumeLiters = 20, TotalCost = 2000 }
        ],
        ExpenseEntries =
        [
            new ExpenseEntry { Id = "e1", VehicleId = "v1", Title = "Oil Change", TotalCost = 3200 },
            new ExpenseEntry { Id = "e2", VehicleId = "v2", Title = "Wash", TotalCost = 300 }
        ],
        Trips =
        [
            new TripEntry { Id = "t1", VehicleId = "v1", StartPlace = "Wada", EndPlace = "Pune", DistanceKm = 150 },
            new TripEntry { Id = "t2", VehicleId = "v2", StartPlace = "Home", EndPlace = "Market", DistanceKm = 3 }
        ],
        TripTracks =
        [
            new TripTrackBackup { TripId = "t1", Points = [new TripPoint { Lat = 19.65, Lon = 73.14, TimestampUtc = DateTime.UtcNow }] },
            new TripTrackBackup { TripId = "t2", Points = [new TripPoint { Lat = 19.66, Lon = 73.15, TimestampUtc = DateTime.UtcNow }] }
        ],
        ParkedLocations =
        [
            new ParkedLocation { VehicleId = "v1", Lat = 18.52, Lon = 73.85, PlaceLabel = "Office" },
            new ParkedLocation { VehicleId = "v2", Lat = 19.65, Lon = 73.14, PlaceLabel = "Home" }
        ],
        Reminders = [new Reminder { Id = "r1", VehicleId = "v1", Title = "Insurance" }],
        PlannerTasks = [new PlannerTask { Id = "p1", VehicleId = "v1", Title = "Dashcam" }],
        Checklists = [new Checklist { Id = "c1", VehicleId = "v1", Title = "Highway" }],
        TyreLogs = [new TyreLog { Id = "ty1", VehicleId = "v1", ActionType = "Rotation" }],
        Documents = [new VehicleDocument { Id = "d1", VehicleId = "v1", Title = "RC Card", LocalFilePath = vaultPath }],
        SavedPlaces = [new SavedPlace { Id = "sp1", Name = "Viveknagar", Lat = 19.654, Lon = 73.138 }],
        PrivacyZones = [new PrivacyZone { Id = "pz1", Name = "Home", Lat = 19.65, Lon = 73.14 }]
    };

    [Fact]
    public void CreateScoped_IsolatesSectionAndActiveVehicleCleanly()
    {
        var full = CreateSampleFullBackup();

        var tripsV1 = BackupService.CreateScoped(full, [BackupSection.Trips], "v1", "Brezza", "3.9.0");
        Assert.Equal("trips", tripsV1.BackupKind);
        Assert.Equal(["trips"], tripsV1.IncludedSections);
        Assert.Equal("v1", tripsV1.VehicleFilterId);
        Assert.Single(tripsV1.Trips);
        Assert.Equal("t1", tripsV1.Trips[0].Id);
        Assert.Single(tripsV1.TripTracks);
        Assert.Equal("t1", tripsV1.TripTracks[0].TripId);
        Assert.Single(tripsV1.ParkedLocations);
        Assert.Empty(tripsV1.FuelEntries);
        Assert.Empty(tripsV1.Vehicles);
        Assert.Empty(tripsV1.SavedPlaces);

        var refuelsAll = BackupService.CreateScoped(full, [BackupSection.Refuels]);
        Assert.Equal("refuels", refuelsAll.BackupKind);
        Assert.Equal(2, refuelsAll.FuelEntries.Count);
        Assert.Empty(refuelsAll.Trips);
        Assert.Empty(refuelsAll.ExpenseEntries);

        var places = BackupService.CreateScoped(full, [BackupSection.Places], "v1", "Brezza");
        Assert.Single(places.SavedPlaces);
        Assert.Single(places.PrivacyZones);
        Assert.Empty(places.Vehicles);
    }

    [Fact]
    public void LegacyJsonWithoutBackupKind_ResolvesAsCompleteBackup()
    {
        const string legacyJson = """
        {
          "SchemaVersion": 3,
          "Vehicles": [{ "Id": "v1", "Name": "Brezza" }],
          "FuelEntries": [{ "Id": "f1", "VehicleId": "v1", "OdometerKm": 100, "VolumeLiters": 10, "TotalCost": 1000 }]
        }
        """;

        var backup = BackupService.Deserialize(legacyJson);
        Assert.True(BackupService.IsCompleteBackup(backup));
        var sections = BackupService.ResolveIncludedSections(backup);
        Assert.Equal(BackupSectionCatalog.All.Count, sections.Count);
    }

    [Fact]
    public void ZipArchive_RoundTripsDataAndFiles_WithChecksumVerification()
    {
        var attachDir = Path.Combine(_tempRoot, "src_attach");
        var vaultDir = Path.Combine(_tempRoot, "src_vault");
        Directory.CreateDirectory(attachDir);
        Directory.CreateDirectory(vaultDir);

        var photoBytes = Encoding.UTF8.GetBytes("fake-jpeg-receipt-data-12345");
        var pdfBytes = Encoding.UTF8.GetBytes("%PDF-1.4 fake insurance document");
        var photoPath = Path.Combine(attachDir, "receipt_1.jpg");
        var pdfPath = Path.Combine(vaultDir, "rc_card.pdf");
        File.WriteAllBytes(photoPath, photoBytes);
        File.WriteAllBytes(pdfPath, pdfBytes);

        var backup = CreateSampleFullBackup(photoPath, pdfPath);
        backup.Documents.Add(new VehicleDocument { Id = "d2", VehicleId = "v1", Title = "Missing File", LocalFilePath = Path.Combine(vaultDir, "does_not_exist.pdf") });

        var zipPath = Path.Combine(_tempRoot, "complete.zip");
        BackupWriteResult writeRes;
        using (var outFs = File.Create(zipPath))
            writeRes = BackupArchiveService.WriteZipArchive(outFs, backup);

        Assert.Equal(2, writeRes.EmbeddedFileCount); // photo reused cleanly across vehicle + refuel
        Assert.Equal(1, writeRes.MissingFileCount);

        BackupInspection inspection;
        using (var inFs = File.OpenRead(zipPath))
        {
            inspection = BackupArchiveService.InspectStream(inFs, "complete.zip");
            Assert.True(inspection.IsZip);
            Assert.True(inspection.IsComplete);
            Assert.True(inspection.IntegrityVerified);
            Assert.Empty(inspection.IntegrityIssues);
            Assert.Equal(2, inspection.EmbeddedFileCount);
            Assert.StartsWith(CarPulseBackup.AttachTokenPrefix, inspection.Backup.Vehicles[0].PhotoPath);
            Assert.StartsWith(CarPulseBackup.AttachTokenPrefix, inspection.Backup.FuelEntries[0].ReceiptPhotoPath);
            Assert.StartsWith(CarPulseBackup.VaultTokenPrefix, inspection.Backup.Documents[0].LocalFilePath);
            Assert.Equal(string.Empty, inspection.Backup.Documents[1].LocalFilePath);

            var dstAttach = Path.Combine(_tempRoot, "dst_attach");
            var dstVault = Path.Combine(_tempRoot, "dst_vault");
            var tokenMap = BackupArchiveService.ExtractFilesForSections(
                inFs,
                inspection.Backup,
                [BackupSection.Garage, BackupSection.Refuels, BackupSection.Documents],
                dstAttach,
                dstVault);

            var restoredPhoto = BackupArchiveService.ResolveRestoredPath(inspection.Backup.FuelEntries[0].ReceiptPhotoPath, tokenMap);
            var restoredPdf = BackupArchiveService.ResolveRestoredPath(inspection.Backup.Documents[0].LocalFilePath, tokenMap);
            Assert.True(File.Exists(restoredPhoto));
            Assert.True(File.Exists(restoredPdf));
            Assert.Equal(photoBytes, File.ReadAllBytes(restoredPhoto!));
            Assert.Equal(pdfBytes, File.ReadAllBytes(restoredPdf!));
        }
    }

    [Fact]
    public void ZipArchive_DetectsTamperedFileAndBlocksPathTraversal()
    {
        var vaultDir = Path.Combine(_tempRoot, "tamper_vault");
        Directory.CreateDirectory(vaultDir);
        var pdfPath = Path.Combine(vaultDir, "policy.pdf");
        File.WriteAllBytes(pdfPath, Encoding.UTF8.GetBytes("original-policy-bytes"));

        var zipPath = Path.Combine(_tempRoot, "tamper.zip");
        using (var fs = File.Create(zipPath))
            BackupArchiveService.WriteZipArchive(fs, CreateSampleFullBackup(vaultPath: pdfPath));

        // Flip bytes inside embedded vault/policy.pdf
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("vault/policy.pdf")!;
            entry.Delete();
            var replacement = archive.CreateEntry("vault/policy.pdf");
            using var ws = replacement.Open();
            var bad = Encoding.UTF8.GetBytes("tampered-policy-bytes");
            ws.Write(bad, 0, bad.Length);
        }

        using (var fs = File.OpenRead(zipPath))
        {
            var insp = BackupArchiveService.InspectStream(fs, "tamper.zip");
            Assert.False(insp.IntegrityVerified);
            Assert.Contains(insp.IntegrityIssues, i => i.Contains("policy.pdf", StringComparison.OrdinalIgnoreCase));
        }

        // Verify zip-slip entry is rejected outright
        var evilZip = Path.Combine(_tempRoot, "evil.zip");
        using (var archive = ZipFile.Open(evilZip, ZipArchiveMode.Create))
        {
            var bad = archive.CreateEntry("../escape.txt");
            using var ws = bad.Open();
            ws.Write(Encoding.UTF8.GetBytes("nope"));
        }

        using (var fs = File.OpenRead(evilZip))
            Assert.Throws<InvalidDataException>(() => BackupArchiveService.InspectStream(fs, "evil.zip"));
    }

    [Fact]
    public void ZipArchive_DeduplicatesIdenticalFileNamesFromDifferentFolders()
    {
        var dirA = Path.Combine(_tempRoot, "a");
        var dirB = Path.Combine(_tempRoot, "b");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        var p1 = Path.Combine(dirA, "receipt.jpg");
        var p2 = Path.Combine(dirB, "receipt.jpg");
        File.WriteAllBytes(p1, Encoding.UTF8.GetBytes("file-A"));
        File.WriteAllBytes(p2, Encoding.UTF8.GetBytes("file-B"));

        var backup = CreateSampleFullBackup(photoPath: p1);
        backup.ExpenseEntries[0].ReceiptPhotoPath = p2;

        var zipPath = Path.Combine(_tempRoot, "dedup.zip");
        using (var fs = File.Create(zipPath))
            BackupArchiveService.WriteZipArchive(fs, backup);

        using (var fs = File.OpenRead(zipPath))
        {
            var insp = BackupArchiveService.InspectStream(fs, "dedup.zip");
            Assert.True(insp.IntegrityVerified);
            Assert.Equal(2, insp.EmbeddedFileCount);
            Assert.NotEqual(insp.Backup.Vehicles[0].PhotoPath, insp.Backup.ExpenseEntries[0].ReceiptPhotoPath);
        }
    }
}
