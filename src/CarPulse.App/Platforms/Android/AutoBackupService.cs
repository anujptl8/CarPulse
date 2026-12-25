using System.Text;
using Android.Content;
using Android.Provider;

namespace CarPulse.App.Platforms.Android;

/// <summary>
/// Writes rotating timestamped JSON backups into a dedicated "backups" folder:
///   1. App external folder: Android/data/com.carpulse.app/files/backups/ (always succeeds, zero permissions)
///   2. Public Documents folder: Documents/CarPulse/backups/ via MediaStore (scoped-storage safe on Android 16)
/// Keeps the latest 10 backup files in BOTH locations so storage stays bounded.
/// </summary>
public static class AutoBackupService
{
    public const int MaxRetainedBackups = 10;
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
        lock (WriteGate)
        {
            var filename = $"carpulse_auto_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.json";
            var bytes = Encoding.UTF8.GetBytes(json);

            // 1. Always keep a local rotating backup inside app backups/
            var appFolder = GetAppBackupsFolder(context);
            var localPath = Path.Combine(appFolder, filename);
            File.WriteAllBytes(localPath, bytes);
            PruneOldAppBackups(appFolder);

            // 2. Also mirror into public Documents/CarPulse/backups/ (survives uninstall on Android 16)
            try
            {
                var resolver = context.ContentResolver;
                var collection = MediaStore.Files.GetContentUri("external");
                if (resolver != null && collection != null)
                {
                    var values = new ContentValues();
                    values.Put(MediaStore.IMediaColumns.DisplayName, filename);
                    values.Put(MediaStore.IMediaColumns.MimeType, "application/json");
                    values.Put(MediaStore.IMediaColumns.RelativePath, PublicRelativePath);

                    var uri = resolver.Insert(collection, values);
                    if (uri != null)
                    {
                        try
                        {
                            using var stream = resolver.OpenOutputStream(uri);
                            if (stream == null)
                            {
                                resolver.Delete(uri, null, null);
                            }
                            else
                            {
                                stream.Write(bytes, 0, bytes.Length);
                                stream.Flush();
                                PruneOldPublicBackups(resolver, collection);
                                return (true, $"{PublicRelativePath}/{filename}");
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

            return (true, $"backups/{filename}");
        }
    }

    private static void PruneOldAppBackups(string folder)
    {
        try
        {
            var old = new DirectoryInfo(folder)
                .GetFiles("carpulse_auto_*.json")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(MaxRetainedBackups);
            foreach (var f in old) f.Delete();
        }
        catch { }
    }

    private static void PruneOldPublicBackups(ContentResolver resolver, global::Android.Net.Uri collection)
    {
        try
        {
            var projection = new[]
            {
                IBaseColumns.Id,
                MediaStore.IMediaColumns.DisplayName
            };
            var selection = $"{MediaStore.IMediaColumns.RelativePath} LIKE ? AND {MediaStore.IMediaColumns.DisplayName} LIKE ?";
            var selectionArgs = new[] { $"{PublicRelativePath}%", "carpulse_auto_%.json" };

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
                        var id = cursor.GetLong(idIdx);
                        var name = cursor.GetString(nameIdx) ?? string.Empty;
                        items.Add((id, name));
                    }
                }
            }

            foreach (var old in items.OrderByDescending(i => i.Name, StringComparer.Ordinal).Skip(MaxRetainedBackups))
            {
                var delUri = ContentUris.WithAppendedId(collection, old.Id);
                resolver.Delete(delUri, null, null);
            }
        }
        catch { }
    }
}
