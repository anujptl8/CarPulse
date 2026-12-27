using System.Text;
using Android.Content;
using Android.Provider;

namespace CarPulse.App.Platforms.Android;

public sealed class LocalBackupFile
{
    public string FileName { get; set; } = string.Empty;
    public string LocalPath { get; set; } = string.Empty;
    public global::Android.Net.Uri? MediaStoreUri { get; set; }
    public long SizeBytes { get; set; }
    public DateTime LastModifiedUtc { get; set; }
    public string KindLabel { get; set; } = "Backup";
    public string AccentHex { get; set; } = "#10B981";
    public bool IsZip { get; set; }
    public bool InPublicFolder { get; set; }

    public string SizeText => SizeBytes >= 1024 * 1024
        ? $"{SizeBytes / (1024.0 * 1024.0):0.0} MB"
        : SizeBytes >= 1024
            ? $"{SizeBytes / 1024.0:0} KB"
            : $"{SizeBytes} B";
}

/// <summary>
/// Writes timestamped backups (auto JSON, pre-restore safety JSON, complete ZIP archives,
/// and separate per-category JSON/ZIP backups) into both:
///   1. App external folder: Android/data/com.carpulse.app/files/backups/ (always succeeds)
///   2. Public Documents folder: Documents/CarPulse/backups/ via MediaStore (survives uninstall on Android 16)
/// </summary>
public static class AutoBackupService
{
    public const int MaxRetainedAutoBackups = 10;
    public const int MaxRetainedSafetySnapshots = 5;
    public const int MaxRetainedCompleteBackups = 5;
    public const int MaxRetainedSectionBackups = 6;
    private const string PublicRelativePath = "Documents/CarPulse/backups";
    private static readonly object WriteGate = new();

    public static string GetAppBackupsFolder(Context context)
    {
        var baseDir = context.GetExternalFilesDir(null)?.AbsolutePath ?? FileSystem.AppDataDirectory;
        var folder = Path.Combine(baseDir, "backups");
        Directory.CreateDirectory(folder);
        return folder;
    }

    public static (bool Ok, string DisplayLocation) WriteBackup(Context context, string json)
    {
        var filename = $"carpulse_auto_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.json";
        var bytes = Encoding.UTF8.GetBytes(json);
        var res = WriteNamedBackup(
            context,
            filename,
            "application/json",
            s => s.Write(bytes, 0, bytes.Length),
            prunePrefix: "carpulse_auto_",
            pruneExt: ".json",
            maxRetained: MaxRetainedAutoBackups);
        return (res.Ok, res.DisplayLocation);
    }

    public static (bool Ok, string DisplayLocation, string LocalPath) WriteSafetySnapshot(Context context, string json)
    {
        var filename = $"carpulse_prerestore_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.json";
        var bytes = Encoding.UTF8.GetBytes(json);
        return WriteNamedBackup(
            context,
            filename,
            "application/json",
            s => s.Write(bytes, 0, bytes.Length),
            prunePrefix: "carpulse_prerestore_",
            pruneExt: ".json",
            maxRetained: MaxRetainedSafetySnapshots);
    }

    public static (bool Ok, string DisplayLocation, string LocalPath) WriteNamedBackup(
        Context context,
        string filename,
        string mimeType,
        Action<Stream> writeContent,
        string? prunePrefix = null,
        string? pruneExt = null,
        int maxRetained = 10)
    {
        lock (WriteGate)
        {
            var appFolder = GetAppBackupsFolder(context);
            var localPath = Path.Combine(appFolder, filename);
            var tempPath = localPath + ".tmp";

            using (var fs = File.Create(tempPath))
            {
                writeContent(fs);
                fs.Flush();
            }
            if (File.Exists(localPath)) File.Delete(localPath);
            File.Move(tempPath, localPath);

            if (!string.IsNullOrWhiteSpace(prunePrefix))
                PruneOldAppBackups(appFolder, prunePrefix, pruneExt ?? string.Empty, maxRetained);

            // Mirror into public Documents/CarPulse/backups/ (survives uninstall on Android 16)
            try
            {
                var resolver = context.ContentResolver;
                var collection = MediaStore.Files.GetContentUri("external");
                if (resolver != null && collection != null)
                {
                    var values = new ContentValues();
                    values.Put(MediaStore.IMediaColumns.DisplayName, filename);
                    values.Put(MediaStore.IMediaColumns.MimeType, mimeType);
                    values.Put(MediaStore.IMediaColumns.RelativePath, PublicRelativePath);

                    var uri = resolver.Insert(collection, values);
                    if (uri != null)
                    {
                        try
                        {
                            using var outStream = resolver.OpenOutputStream(uri);
                            if (outStream == null)
                            {
                                resolver.Delete(uri, null, null);
                            }
                            else
                            {
                                using var inStream = File.OpenRead(localPath);
                                inStream.CopyTo(outStream);
                                outStream.Flush();
                                if (!string.IsNullOrWhiteSpace(prunePrefix))
                                    PruneOldPublicBackups(resolver, collection, prunePrefix, pruneExt ?? string.Empty, maxRetained);
                                return (true, $"{PublicRelativePath}/{filename}", localPath);
                            }
                        }
                        catch
                        {
                            try { resolver.Delete(uri, null, null); } catch { }
                            throw;
                        }
                    }
                }
            }
            catch
            {
                // Fall back cleanly to app backups folder if MediaStore is unavailable
            }

            return (true, $"backups/{filename}", localPath);
        }
    }

    public static List<LocalBackupFile> ListLocalBackups(Context context)
    {
        var byName = new Dictionary<string, LocalBackupFile>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var appFolder = GetAppBackupsFolder(context);
            foreach (var f in new DirectoryInfo(appFolder).GetFiles("carpulse_*.*"))
            {
                if (!f.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase) &&
                    !f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                    continue;

                var (label, accent) = ClassifyBackupFile(f.Name);
                byName[f.Name] = new LocalBackupFile
                {
                    FileName = f.Name,
                    LocalPath = f.FullName,
                    SizeBytes = f.Length,
                    LastModifiedUtc = f.LastWriteTimeUtc,
                    KindLabel = label,
                    AccentHex = accent,
                    IsZip = f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
                };
            }
        }
        catch { }

        try
        {
            var resolver = context.ContentResolver;
            var collection = MediaStore.Files.GetContentUri("external");
            if (resolver != null && collection != null)
            {
                var projection = new[]
                {
                    IBaseColumns.Id,
                    MediaStore.IMediaColumns.DisplayName,
                    MediaStore.IMediaColumns.Size,
                    MediaStore.IMediaColumns.DateModified
                };
                var selection = $"{MediaStore.IMediaColumns.RelativePath} LIKE ? AND {MediaStore.IMediaColumns.DisplayName} LIKE ?";
                var selectionArgs = new[] { $"{PublicRelativePath}%", "carpulse_%" };

                using var cursor = resolver.Query(collection, projection, selection, selectionArgs, null);
                if (cursor != null)
                {
                    var idIdx = cursor.GetColumnIndex(IBaseColumns.Id);
                    var nameIdx = cursor.GetColumnIndex(MediaStore.IMediaColumns.DisplayName);
                    var sizeIdx = cursor.GetColumnIndex(MediaStore.IMediaColumns.Size);
                    var modIdx = cursor.GetColumnIndex(MediaStore.IMediaColumns.DateModified);
                    while (cursor.MoveToNext())
                    {
                        if (idIdx < 0 || nameIdx < 0) continue;
                        var name = cursor.GetString(nameIdx) ?? string.Empty;
                        if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                            !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                            continue;

                        var id = cursor.GetLong(idIdx);
                        var uri = ContentUris.WithAppendedId(collection, id);
                        if (byName.TryGetValue(name, out var existing))
                        {
                            existing.MediaStoreUri = uri;
                            existing.InPublicFolder = true;
                        }
                        else
                        {
                            var size = sizeIdx >= 0 ? cursor.GetLong(sizeIdx) : 0;
                            var modSec = modIdx >= 0 ? cursor.GetLong(modIdx) : 0;
                            var (label, accent) = ClassifyBackupFile(name);
                            byName[name] = new LocalBackupFile
                            {
                                FileName = name,
                                MediaStoreUri = uri,
                                SizeBytes = size,
                                LastModifiedUtc = modSec > 0 ? DateTimeOffset.FromUnixTimeSeconds(modSec).UtcDateTime : DateTime.UtcNow,
                                KindLabel = label,
                                AccentHex = accent,
                                IsZip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase),
                                InPublicFolder = true
                            };
                        }
                    }
                }
            }
        }
        catch { }

        return byName.Values
            .OrderByDescending(b => b.LastModifiedUtc)
            .ThenByDescending(b => b.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static Stream OpenReadStream(Context context, LocalBackupFile file)
    {
        if (!string.IsNullOrWhiteSpace(file.LocalPath) && File.Exists(file.LocalPath))
            return File.OpenRead(file.LocalPath);
        if (file.MediaStoreUri != null)
        {
            var stream = context.ContentResolver?.OpenInputStream(file.MediaStoreUri);
            if (stream != null) return stream;
        }
        throw new FileNotFoundException($"Backup file is no longer accessible: {file.FileName}");
    }

    public static async Task<string> GetShareableFilePathAsync(Context context, LocalBackupFile file)
    {
        if (!string.IsNullOrWhiteSpace(file.LocalPath) && File.Exists(file.LocalPath))
            return file.LocalPath;

        var cachePath = Path.Combine(FileSystem.CacheDirectory, file.FileName);
        await using var src = OpenReadStream(context, file);
        await using var dst = File.Create(cachePath);
        await src.CopyToAsync(dst);
        return cachePath;
    }

    public static void DeleteLocalBackup(Context context, LocalBackupFile file)
    {
        lock (WriteGate)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(file.LocalPath) && File.Exists(file.LocalPath))
                    File.Delete(file.LocalPath);
            }
            catch { }

            try
            {
                if (file.MediaStoreUri != null)
                    context.ContentResolver?.Delete(file.MediaStoreUri, null, null);
            }
            catch { }
        }
    }

    private static (string Label, string Accent) ClassifyBackupFile(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.StartsWith("carpulse_complete_")) return ("Complete", "#0D9488");
        if (n.StartsWith("carpulse_full_")) return ("Full JSON", "#0D9488");
        if (n.StartsWith("carpulse_prerestore_")) return ("Pre-Restore", "#F59E0B");
        if (n.StartsWith("carpulse_auto_")) return ("Auto", "#64748B");
        if (n.StartsWith("carpulse_garage_")) return ("Garage", "#0D9488");
        if (n.StartsWith("carpulse_refuels_")) return ("Refuels", "#10B981");
        if (n.StartsWith("carpulse_expenses_")) return ("Service", "#38BDF8");
        if (n.StartsWith("carpulse_trips_")) return ("Trips", "#6366F1");
        if (n.StartsWith("carpulse_reminders_")) return ("Reminders", "#F59E0B");
        if (n.StartsWith("carpulse_planner_")) return ("Planner", "#A78BFA");
        if (n.StartsWith("carpulse_tyres_")) return ("Tyres", "#EC4899");
        if (n.StartsWith("carpulse_documents_")) return ("Documents", "#06B6D4");
        if (n.StartsWith("carpulse_places_")) return ("Places", "#84CC16");
        return ("Backup", "#10B981");
    }

    private static void PruneOldAppBackups(string folder, string prefix, string ext, int maxRetained)
    {
        try
        {
            var pattern = $"{prefix}*{ext}";
            var old = new DirectoryInfo(folder)
                .GetFiles(pattern)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(maxRetained);
            foreach (var f in old) f.Delete();
        }
        catch { }
    }

    private static void PruneOldPublicBackups(
        ContentResolver resolver,
        global::Android.Net.Uri collection,
        string prefix,
        string ext,
        int maxRetained)
    {
        try
        {
            var projection = new[]
            {
                IBaseColumns.Id,
                MediaStore.IMediaColumns.DisplayName
            };
            var selection = $"{MediaStore.IMediaColumns.RelativePath} LIKE ? AND {MediaStore.IMediaColumns.DisplayName} LIKE ?";
            var selectionArgs = new[] { $"{PublicRelativePath}%", $"{prefix}%{ext}" };

            var items = new List<(long Id, string Name)>();
            using (var cursor = resolver.Query(collection, projection, selection, selectionArgs, null))
            {
                if (cursor != null)
                {
                    var idIdx = cursor.GetColumnIndex(IBaseColumns.Id);
                    var nameIdx = cursor.GetColumnIndex(MediaStore.IMediaColumns.DisplayName);
                    while (cursor.MoveToNext())
                    {
                        if (idIdx < 0 || nameIdx < 0) continue;
                        items.Add((cursor.GetLong(idIdx), cursor.GetString(nameIdx) ?? string.Empty));
                    }
                }
            }

            foreach (var old in items.OrderByDescending(i => i.Name, StringComparer.Ordinal).Skip(maxRetained))
            {
                var delUri = ContentUris.WithAppendedId(collection, old.Id);
                resolver.Delete(delUri, null, null);
            }
        }
        catch { }
    }
}
