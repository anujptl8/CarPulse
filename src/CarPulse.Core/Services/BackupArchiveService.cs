using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CarPulse.Core.Services;

public sealed class BackupManifest
{
    public int SchemaVersion { get; set; } = CarPulseBackup.CurrentSchemaVersion;
    public string BackupKind { get; set; } = "full";
    public List<string> IncludedSections { get; set; } = [];
    public string AppVersion { get; set; } = string.Empty;
    public string? VehicleFilterId { get; set; }
    public string? VehicleFilterName { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string BackupJsonSha256 { get; set; } = string.Empty;
    public long BackupJsonSizeBytes { get; set; }
    public Dictionary<string, int> SectionCounts { get; set; } = [];
    public List<BackupEmbeddedFile> Files { get; set; } = [];
}

public sealed class BackupInspection
{
    public string FileName { get; set; } = string.Empty;
    public bool IsZip { get; set; }
    public CarPulseBackup Backup { get; set; } = new();
    public BackupManifest? Manifest { get; set; }
    public List<BackupSection> AvailableSections { get; set; } = [];
    public Dictionary<BackupSection, int> SectionCounts { get; set; } = [];
    public bool IntegrityVerified { get; set; }
    public List<string> IntegrityIssues { get; set; } = [];
    public int MissingFilesSkippedOnExport { get; set; }

    public bool IsComplete => BackupService.IsCompleteBackup(Backup);
    public int EmbeddedFileCount => Manifest?.Files.Count ?? Backup.EmbeddedFiles.Count;
}

public sealed class BackupWriteResult
{
    public int EmbeddedFileCount { get; set; }
    public int MissingFileCount { get; set; }
    public long TotalFileBytes { get; set; }
}

/// <summary>
/// Reads and writes portable Car Pulse backup archives (.zip containing backup.json,
/// manifest.json with SHA-256 checksums, and referenced attachments/vault files) as well
/// as standalone .json backups.
/// </summary>
public static class BackupArchiveService
{
    public const string BackupEntryName = "backup.json";
    public const string ManifestEntryName = "manifest.json";

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static int CountReferencedFiles(CarPulseBackup backup)
    {
        var count = 0;
        count += backup.Vehicles.Count(v => !string.IsNullOrWhiteSpace(v.PhotoPath));
        count += backup.FuelEntries.Count(f => !string.IsNullOrWhiteSpace(f.ReceiptPhotoPath));
        count += backup.ExpenseEntries.Count(e => !string.IsNullOrWhiteSpace(e.ReceiptPhotoPath));
        count += backup.Documents.Count(d => !string.IsNullOrWhiteSpace(d.LocalFilePath));
        return count;
    }

    public static int CountExistingLocalFiles(CarPulseBackup backup, Func<string, bool>? isAllowedPath = null)
    {
        var paths = EnumerateLocalPaths(backup, isAllowedPath);
        return paths.Count;
    }

    public static BackupWriteResult WriteZipArchive(
        Stream destination,
        CarPulseBackup sourceBackup,
        Func<string, bool>? isAllowedSourcePath = null)
    {
        var backup = BackupService.Clone(sourceBackup);
        var embeddedList = new List<BackupEmbeddedFile>();
        var filesToCopy = new List<(string ArchivePath, string SourcePath, BackupEmbeddedFile Meta)>();
        var sourceToArchive = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missingCount = 0;
        long totalFileBytes = 0;

        string? StageFile(string? localPath, string bucket, string tokenPrefix)
        {
            if (string.IsNullOrWhiteSpace(localPath)) return localPath;
            if (localPath.StartsWith(CarPulseBackup.AttachTokenPrefix, StringComparison.Ordinal) ||
                localPath.StartsWith(CarPulseBackup.VaultTokenPrefix, StringComparison.Ordinal))
                return localPath;

            if (!File.Exists(localPath))
            {
                missingCount++;
                return string.Empty;
            }

            string fullPath;
            try { fullPath = Path.GetFullPath(localPath); }
            catch { missingCount++; return string.Empty; }

            if (isAllowedSourcePath != null && !isAllowedSourcePath(fullPath))
            {
                missingCount++;
                return string.Empty;
            }

            if (sourceToArchive.TryGetValue(fullPath, out var existingToken))
                return existingToken;

            var safeName = MakeUniqueSafeFileName(Path.GetFileName(fullPath), bucket, usedNames);
            var archivePath = $"{bucket}/{safeName}";
            var info = new FileInfo(fullPath);
            var meta = new BackupEmbeddedFile
            {
                ArchivePath = archivePath,
                Bucket = bucket,
                FileName = safeName,
                SizeBytes = info.Length,
                Sha256 = ComputeFileSha256(fullPath)
            };
            embeddedList.Add(meta);
            filesToCopy.Add((archivePath, fullPath, meta));
            totalFileBytes += info.Length;

            var token = $"{tokenPrefix}{safeName}";
            sourceToArchive[fullPath] = token;
            return token;
        }

        foreach (var v in backup.Vehicles)
            v.PhotoPath = StageFile(v.PhotoPath, "attachments", CarPulseBackup.AttachTokenPrefix) ?? string.Empty;
        foreach (var f in backup.FuelEntries)
            f.ReceiptPhotoPath = StageFile(f.ReceiptPhotoPath, "attachments", CarPulseBackup.AttachTokenPrefix) ?? string.Empty;
        foreach (var e in backup.ExpenseEntries)
            e.ReceiptPhotoPath = StageFile(e.ReceiptPhotoPath, "attachments", CarPulseBackup.AttachTokenPrefix) ?? string.Empty;
        foreach (var d in backup.Documents)
            d.LocalFilePath = StageFile(d.LocalFilePath, "vault", CarPulseBackup.VaultTokenPrefix) ?? string.Empty;

        backup.IncludesFiles = true;
        backup.EmbeddedFiles = embeddedList;

        var backupJsonBytes = Encoding.UTF8.GetBytes(BackupService.Serialize(backup));
        var backupSha = ComputeBytesSha256(backupJsonBytes);

        var sections = BackupService.ResolveIncludedSections(backup);
        var manifest = new BackupManifest
        {
            SchemaVersion = backup.SchemaVersion,
            BackupKind = backup.BackupKind,
            IncludedSections = backup.IncludedSections.Count > 0
                ? backup.IncludedSections.ToList()
                : sections.Select(s => BackupSectionCatalog.Get(s).Key).ToList(),
            AppVersion = backup.AppVersion,
            VehicleFilterId = backup.VehicleFilterId,
            VehicleFilterName = backup.VehicleFilterName,
            CreatedAtUtc = backup.ExportedAtUtc,
            BackupJsonSha256 = backupSha,
            BackupJsonSizeBytes = backupJsonBytes.LongLength,
            SectionCounts = sections.ToDictionary(
                s => BackupSectionCatalog.Get(s).Key,
                s => BackupSectionCatalog.GetCount(backup, s)),
            Files = embeddedList
        };
        var manifestBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest, ManifestJsonOptions));

        using (var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
            using (var ms = manifestEntry.Open())
                ms.Write(manifestBytes, 0, manifestBytes.Length);

            var dataEntry = archive.CreateEntry(BackupEntryName, CompressionLevel.Optimal);
            using (var ds = dataEntry.Open())
                ds.Write(backupJsonBytes, 0, backupJsonBytes.Length);

            foreach (var (archivePath, sourcePath, _) in filesToCopy)
            {
                var level = IsLikelyCompressed(sourcePath) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
                var entry = archive.CreateEntry(archivePath, level);
                using var src = File.OpenRead(sourcePath);
                using var dst = entry.Open();
                src.CopyTo(dst);
            }
        }

        return new BackupWriteResult
        {
            EmbeddedFileCount = embeddedList.Count,
            MissingFileCount = missingCount,
            TotalFileBytes = totalFileBytes
        };
    }

    public static BackupInspection InspectStream(Stream stream, string fileName, bool verifyEmbeddedChecksums = true)
    {
        if (!stream.CanSeek)
        {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;
            return InspectStream(ms, fileName, verifyEmbeddedChecksums);
        }

        var isZip = IsZipHeader(stream) || fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        stream.Position = 0;

        if (!isZip)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            var json = reader.ReadToEnd();
            var backup = BackupService.Deserialize(json);
            var sections = BackupService.ResolveIncludedSections(backup);
            return new BackupInspection
            {
                FileName = fileName,
                IsZip = false,
                Backup = backup,
                AvailableSections = sections,
                SectionCounts = sections.ToDictionary(s => s, s => BackupSectionCatalog.GetCount(backup, s)),
                IntegrityVerified = true
            };
        }

        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var issues = new List<string>();

        foreach (var entry in archive.Entries)
        {
            if (!IsSafeArchivePath(entry.FullName))
                throw new InvalidDataException($"Backup archive contains an unsafe file path: {entry.FullName}");
        }

        var manifestEntry = archive.GetEntry(ManifestEntryName);
        BackupManifest? manifest = null;
        if (manifestEntry != null)
        {
            using var ms = manifestEntry.Open();
            using var sr = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            manifest = JsonSerializer.Deserialize<BackupManifest>(sr.ReadToEnd(), ManifestJsonOptions);
        }

        var dataEntry = archive.GetEntry(BackupEntryName)
                        ?? throw new InvalidDataException("Backup archive is missing backup.json.");
        byte[] dataBytes;
        using (var ds = dataEntry.Open())
        using (var ms = new MemoryStream())
        {
            ds.CopyTo(ms);
            dataBytes = ms.ToArray();
        }

        if (manifest != null && !string.IsNullOrWhiteSpace(manifest.BackupJsonSha256))
        {
            var actual = ComputeBytesSha256(dataBytes);
            if (!string.Equals(actual, manifest.BackupJsonSha256, StringComparison.OrdinalIgnoreCase))
                issues.Add("backup.json checksum mismatch (file may be corrupted or modified).");
        }

        if (verifyEmbeddedChecksums && manifest?.Files is { Count: > 0 })
        {
            foreach (var f in manifest.Files)
            {
                if (!IsSafeArchivePath(f.ArchivePath))
                {
                    issues.Add($"Unsafe embedded path: {f.ArchivePath}");
                    continue;
                }
                var fe = archive.GetEntry(f.ArchivePath);
                if (fe == null)
                {
                    issues.Add($"Missing embedded file: {f.FileName}");
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(f.Sha256))
                {
                    using var es = fe.Open();
                    var actual = ComputeStreamSha256(es);
                    if (!string.Equals(actual, f.Sha256, StringComparison.OrdinalIgnoreCase))
                        issues.Add($"Checksum mismatch for {f.FileName}");
                }
            }
        }

        var parsed = BackupService.Deserialize(Encoding.UTF8.GetString(dataBytes));
        var avail = BackupService.ResolveIncludedSections(parsed);
        return new BackupInspection
        {
            FileName = fileName,
            IsZip = true,
            Backup = parsed,
            Manifest = manifest,
            AvailableSections = avail,
            SectionCounts = avail.ToDictionary(s => s, s => BackupSectionCatalog.GetCount(parsed, s)),
            IntegrityVerified = manifest != null && issues.Count == 0,
            IntegrityIssues = issues
        };
    }

    /// <summary>
    /// Extracts only the embedded files needed by the selected restore sections into the
    /// caller-supplied attachments and vault directories, returning a token -> local path map.
    /// </summary>
    public static Dictionary<string, string> ExtractFilesForSections(
        Stream zipStream,
        CarPulseBackup backup,
        IReadOnlyCollection<BackupSection> selectedSections,
        string attachmentsDir,
        string vaultDir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var neededTokens = CollectNeededTokens(backup, selectedSections);
        if (neededTokens.Count == 0) return map;

        Directory.CreateDirectory(attachmentsDir);
        Directory.CreateDirectory(vaultDir);

        zipStream.Position = 0;
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);

        foreach (var token in neededTokens)
        {
            string bucket;
            string fileName;
            string destRoot;
            if (token.StartsWith(CarPulseBackup.AttachTokenPrefix, StringComparison.Ordinal))
            {
                bucket = "attachments";
                fileName = token[CarPulseBackup.AttachTokenPrefix.Length..];
                destRoot = attachmentsDir;
            }
            else if (token.StartsWith(CarPulseBackup.VaultTokenPrefix, StringComparison.Ordinal))
            {
                bucket = "vault";
                fileName = token[CarPulseBackup.VaultTokenPrefix.Length..];
                destRoot = vaultDir;
            }
            else
            {
                continue;
            }

            var safeName = SanitizeFileName(fileName);
            var archivePath = $"{bucket}/{fileName}";
            if (!IsSafeArchivePath(archivePath)) continue;

            var entry = archive.GetEntry(archivePath);
            if (entry == null) continue;

            var destPath = Path.GetFullPath(Path.Combine(destRoot, safeName));
            var fullRoot = Path.GetFullPath(destRoot);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
                fullRoot += Path.DirectorySeparatorChar;
            if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                continue;

            using var src = entry.Open();
            using var dst = File.Create(destPath);
            src.CopyTo(dst);
            map[token] = destPath;
        }

        return map;
    }

    public static string? ResolveRestoredPath(string? originalPath, IReadOnlyDictionary<string, string>? tokenMap)
    {
        if (string.IsNullOrWhiteSpace(originalPath)) return string.Empty;
        if (tokenMap != null && tokenMap.TryGetValue(originalPath, out var mapped))
            return mapped;
        if (originalPath.StartsWith(CarPulseBackup.AttachTokenPrefix, StringComparison.Ordinal) ||
            originalPath.StartsWith(CarPulseBackup.VaultTokenPrefix, StringComparison.Ordinal))
            return string.Empty;
        return originalPath;
    }

    private static HashSet<string> CollectNeededTokens(CarPulseBackup backup, IReadOnlyCollection<BackupSection> sections)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddIfToken(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) &&
                (p.StartsWith(CarPulseBackup.AttachTokenPrefix, StringComparison.Ordinal) ||
                 p.StartsWith(CarPulseBackup.VaultTokenPrefix, StringComparison.Ordinal)))
                set.Add(p);
        }

        if (sections.Contains(BackupSection.Garage))
            foreach (var v in backup.Vehicles) AddIfToken(v.PhotoPath);
        if (sections.Contains(BackupSection.Refuels))
            foreach (var f in backup.FuelEntries) AddIfToken(f.ReceiptPhotoPath);
        if (sections.Contains(BackupSection.Expenses))
            foreach (var e in backup.ExpenseEntries) AddIfToken(e.ReceiptPhotoPath);
        if (sections.Contains(BackupSection.Documents))
            foreach (var d in backup.Documents) AddIfToken(d.LocalFilePath);
        return set;
    }

    private static HashSet<string> EnumerateLocalPaths(CarPulseBackup backup, Func<string, bool>? isAllowedPath)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void TryAdd(string? p)
        {
            if (string.IsNullOrWhiteSpace(p) || !File.Exists(p)) return;
            try
            {
                var full = Path.GetFullPath(p);
                if (isAllowedPath == null || isAllowedPath(full))
                    set.Add(full);
            }
            catch { }
        }

        foreach (var v in backup.Vehicles) TryAdd(v.PhotoPath);
        foreach (var f in backup.FuelEntries) TryAdd(f.ReceiptPhotoPath);
        foreach (var e in backup.ExpenseEntries) TryAdd(e.ReceiptPhotoPath);
        foreach (var d in backup.Documents) TryAdd(d.LocalFilePath);
        return set;
    }

    private static bool IsZipHeader(Stream stream)
    {
        if (stream.Length < 4) return false;
        Span<byte> header = stackalloc byte[4];
        var read = stream.Read(header);
        stream.Position = 0;
        return read == 4 && header[0] == (byte)'P' && header[1] == (byte)'K' &&
               (header[2] == 3 || header[2] == 5 || header[2] == 7);
    }

    public static bool IsSafeArchivePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path.Contains('\\') || path.StartsWith('/') || path.Contains(':')) return false;
        var parts = path.Split('/');
        return parts.All(p => p.Length > 0 && p != "." && p != "..");
    }

    private static string SanitizeFileName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var clean = new string(raw.Where(c => !invalid.Contains(c) && c != '/' && c != '\\').ToArray()).Trim();
        return string.IsNullOrWhiteSpace(clean) ? $"file_{Guid.NewGuid():N}" : clean;
    }

    private static string MakeUniqueSafeFileName(string raw, string bucket, HashSet<string> used)
    {
        var safe = SanitizeFileName(raw);
        var key = $"{bucket}/{safe}";
        if (used.Add(key)) return safe;

        var stem = Path.GetFileNameWithoutExtension(safe);
        var ext = Path.GetExtension(safe);
        for (int i = 2; i < 10000; i++)
        {
            var candidate = $"{stem}_{i}{ext}";
            if (used.Add($"{bucket}/{candidate}"))
                return candidate;
        }
        var fallback = $"{stem}_{Guid.NewGuid():N}{ext}";
        used.Add($"{bucket}/{fallback}");
        return fallback;
    }

    private static bool IsLikelyCompressed(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".heic" or ".heif" or ".gif" or ".pdf" or ".zip";
    }

    private static string ComputeFileSha256(string path)
    {
        using var fs = File.OpenRead(path);
        return ComputeStreamSha256(fs);
    }

    private static string ComputeStreamSha256(Stream stream)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    private static string ComputeBytesSha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
