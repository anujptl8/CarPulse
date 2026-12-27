namespace CarPulse.App.Services;

public sealed class AttachmentStore
{
    private readonly string _root = Path.Combine(FileSystem.AppDataDirectory, "attachments");
    private readonly string _vaultRoot = Path.Combine(FileSystem.AppDataDirectory, "vault");

    public string AttachmentsDirectory => _root;
    public string VaultDirectory => _vaultRoot;

    public bool IsManagedFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return IsWithin(path, _root) || IsWithin(path, _vaultRoot);
    }

    private static bool IsWithin(string path, string root)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            var fullRoot = Path.GetFullPath(root);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
                fullRoot += Path.DirectorySeparatorChar;
            return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public async Task<string?> PickAndSavePhotoAsync(string prefix)
    {
        try
        {
            var picked = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions
            {
                Title = "Select receipt or vehicle photo",
                SelectionLimit = 1
            });
            var result = picked.FirstOrDefault();
            if (result == null) return null;

            Directory.CreateDirectory(_root);
            var ext = Path.GetExtension(result.FileName);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".jpg";
            var destName = $"{prefix}_{Guid.NewGuid():N}{ext}";
            var destPath = Path.Combine(_root, destName);

            await using var src = await result.OpenReadAsync();
            await using var dst = File.Create(destPath);
            await src.CopyToAsync(dst);
            return destPath;
        }
        catch
        {
            return null;
        }
    }

    public void TryDelete(string? path) => TryDeleteWithin(path, _root);

    public void TryDeleteVaultFile(string? path) => TryDeleteWithin(path, _vaultRoot);

    public void TryDeleteAnyManaged(string? path)
    {
        TryDeleteWithin(path, _root);
        TryDeleteWithin(path, _vaultRoot);
    }

    private static void TryDeleteWithin(string? path, string allowedRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            var fullPath = Path.GetFullPath(path);
            var fullRoot = Path.GetFullPath(allowedRoot);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
                fullRoot += Path.DirectorySeparatorChar;
            if (fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch
        {
            // Non-fatal cleanup
        }
    }
}
