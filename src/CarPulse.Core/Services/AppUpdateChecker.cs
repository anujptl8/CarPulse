using System.Security.Cryptography;
using System.Text.Json;

namespace CarPulse.Core.Services;

public sealed class AvailableUpdate
{
    public string CurrentVersion { get; set; } = string.Empty;
    public string LatestVersion { get; set; } = string.Empty;
    public string TagName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public long AssetSizeBytes { get; set; }
    public string? Sha256Url { get; set; }
    public string ReleaseNotes { get; set; } = string.Empty;
    public string ReleasePageUrl { get; set; } = string.Empty;
    public DateTime CheckedAtUtc { get; set; } = DateTime.UtcNow;
}

public static class AppUpdateChecker
{
    public const string ReleasesApiUrl = "https://api.github.com/repos/anujptl8/CarPulse/releases?per_page=20";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/anujptl8/CarPulse/releases/latest";
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);
    public static readonly TimeSpan InstantCheckCooldown = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan PostponeDuration = TimeSpan.FromDays(2);

    public static Version? ParseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];
        if (s.Length == 0 || !char.IsDigit(s[0])) return null;

        // Require dotted numeric form (ignore non-version tags like "latest" or prerelease suffixes).
        var parts = s.Split('.');
        if (parts.Length is < 2 or > 4) return null;

        var nums = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var n) || n < 0)
                return null;
            nums[i] = n;
        }
        return new Version(nums[0], nums[1], nums[2], nums[3]);
    }

    public static bool IsNewerVersion(string currentVersion, string candidateVersion)
    {
        var cur = ParseVersion(currentVersion);
        var cand = ParseVersion(candidateVersion);
        return cur != null && cand != null && cand > cur;
    }

    public static bool ShouldCheckNow(DateTime? lastCheckedUtc, DateTime nowUtc)
    {
        if (!lastCheckedUtc.HasValue) return true;
        var lastUtc = lastCheckedUtc.Value.ToUniversalTime();
        var curUtc = nowUtc.ToUniversalTime();
        if (curUtc < lastUtc) return true;
        var lastLocal = lastUtc.ToLocalTime();
        var curLocal = curUtc.ToLocalTime();
        return lastLocal.Year != curLocal.Year ||
               lastLocal.Month != curLocal.Month ||
               lastLocal.Day != curLocal.Day ||
               lastLocal.Hour != curLocal.Hour;
    }

    public static bool IsPostponed(DateTime? postponedUntilUtc, DateTime nowUtc) =>
        postponedUntilUtc.HasValue && nowUtc.ToUniversalTime() < postponedUntilUtc.Value.ToUniversalTime();

    public static bool ShouldShowPopup(AvailableUpdate? update, DateTime? postponedUntilUtc, string currentVersion, DateTime nowUtc) =>
        update != null && !IsPostponed(postponedUntilUtc, nowUtc) && IsNewerVersion(currentVersion, update.LatestVersion);

    public static bool ShouldShowBanner(AvailableUpdate? update, DateTime? postponedUntilUtc, string currentVersion, DateTime nowUtc) =>
        ShouldShowPopup(update, postponedUntilUtc, currentVersion, nowUtc);

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        var host = uri.Host;
        return host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    public static string? ParseExpectedSha256(string? checksumText)
    {
        if (string.IsNullOrWhiteSpace(checksumText)) return null;
        var firstToken = checksumText.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (firstToken is not { Length: 64 }) return null;
        return firstToken.All(Uri.IsHexDigit) ? firstToken.ToLowerInvariant() : null;
    }

    public static string ComputeFileSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexStringLower(hash);
    }

    public static string SanitizeAssetFileName(string? name)
    {
        var fileName = Path.GetFileName(string.IsNullOrWhiteSpace(name) ? "CarPulse-update.apk" : name.Trim());
        var cleaned = new string(fileName.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_').ToArray());
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "CarPulse-update.apk";
        if (!cleaned.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) cleaned += ".apk";
        return cleaned;
    }

    public static AvailableUpdate? FindLatestUpdateFromReleasesJson(string json, string currentVersion, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var currentParsed = ParseVersion(currentVersion);
        if (currentParsed == null) return null;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
            return ParseReleaseElement(doc.RootElement, currentVersion, currentParsed, nowUtc);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

        Version? bestVer = null;
        AvailableUpdate? bestUpdate = null;

        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            var candidate = ParseReleaseElement(rel, currentVersion, currentParsed, nowUtc);
            if (candidate == null) continue;
            var ver = ParseVersion(candidate.LatestVersion);
            if (ver == null || (bestVer != null && ver <= bestVer)) continue;
            bestVer = ver;
            bestUpdate = candidate;
        }

        return bestUpdate;
    }

    private static AvailableUpdate? ParseReleaseElement(JsonElement rel, string currentVersion, Version currentParsed, DateTime nowUtc)
    {
        if (rel.ValueKind != JsonValueKind.Object) return null;
        if (GetBool(rel, "draft") || GetBool(rel, "prerelease")) return null;

        var tagName = GetString(rel, "tag_name");
        var ver = ParseVersion(tagName);
        if (ver == null || ver <= currentParsed) return null;

        if (!rel.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        JsonElement? chosenApk = null;
        var shaMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object) continue;
            var name = GetString(asset, "name");
            var url = GetString(asset, "browser_download_url");
            if (!IsTrustedDownloadUrl(url)) continue;

            if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
            {
                shaMap[name] = url;
            }
            else if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
            {
                if (!chosenApk.HasValue || name.Contains("arm64", StringComparison.OrdinalIgnoreCase))
                    chosenApk = asset;
            }
        }

        if (!chosenApk.HasValue) return null;

        var apkName = GetString(chosenApk.Value, "name");
        var apkUrl = GetString(chosenApk.Value, "browser_download_url");
        var apkSize = chosenApk.Value.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var s) ? s : 0L;
        shaMap.TryGetValue($"{apkName}.sha256", out var shaUrl);

        return new AvailableUpdate
        {
            CurrentVersion = currentVersion,
            LatestVersion = tagName.TrimStart('v', 'V'),
            TagName = tagName,
            DownloadUrl = apkUrl,
            AssetName = SanitizeAssetFileName(apkName),
            AssetSizeBytes = apkSize,
            Sha256Url = shaUrl,
            ReleaseNotes = GetString(rel, "body"),
            ReleasePageUrl = GetString(rel, "html_url"),
            CheckedAtUtc = nowUtc
        };
    }

    public static string SerializeUpdate(AvailableUpdate update) =>
        JsonSerializer.Serialize(update);

    public static AvailableUpdate? DeserializeUpdate(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var u = JsonSerializer.Deserialize<AvailableUpdate>(json);
            if (u == null || string.IsNullOrWhiteSpace(u.LatestVersion) || !IsTrustedDownloadUrl(u.DownloadUrl))
                return null;
            return u;
        }
        catch
        {
            return null;
        }
    }

    private static bool GetBool(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.True;

    private static string GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? string.Empty).Trim()
            : string.Empty;
}
