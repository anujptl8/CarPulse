using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Services;

public static class PlaceLookupService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Regex AdminSuffixRegex = new(@"\s+(Subdistrict|Taluka|Tehsil|Mandal|District)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HighwayCodeRegex = new(@"^(NH|SH|MDR|ODR)\s*\d+[A-Z]?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static PlaceLookupService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App/3.8 (https://github.com/anujptl8/CarPulse)");
    }

    /// <summary>
    /// Resolves a friendly in-app label. Privacy zone names (e.g. "Home", "Work") are used locally
    /// without sending the coordinates online.
    /// </summary>
    public static async Task<string> ResolveFriendlyPlaceAsync(
        double lat,
        double lon,
        IReadOnlyList<PrivacyZone>? privacyZones,
        bool lookupEnabled)
    {
        if (privacyZones != null)
        {
            foreach (var z in privacyZones)
            {
                if (z.RadiusMeters > 0 && TripAnalyticsService.HaversineMeters(lat, lon, z.Lat, z.Lon) <= z.RadiusMeters)
                    return string.IsNullOrWhiteSpace(z.Name) ? string.Empty : z.Name.Trim();
            }
        }

        return await ReverseGeocodeSafeAsync(lat, lon, privacyZones, lookupEnabled);
    }

    private static async Task<string> ReverseGeocodeSafeAsync(
        double lat,
        double lon,
        IReadOnlyList<PrivacyZone>? privacyZones,
        bool lookupEnabled)
    {
        if (!lookupEnabled) return string.Empty;
        if (TripAnalyticsService.IsInsidePrivacyZone(lat, lon, privacyZones))
            return string.Empty;

        try
        {
            // zoom=16 gives street/locality precision and avoids snapping to distant village centroids.
            var url = $"https://nominatim.openstreetmap.org/reverse?format=json&zoom=16&addressdetails=1&lat={lat.ToString("0.#####", CultureInfo.InvariantCulture)}&lon={lon.ToString("0.#####", CultureInfo.InvariantCulture)}";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return string.Empty;
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("address", out var addr) && addr.ValueKind == JsonValueKind.Object)
            {
                string Read(string k) =>
                    addr.TryGetProperty(k, out var el) && el.ValueKind == JsonValueKind.String
                        ? AdminSuffixRegex.Replace(el.GetString()?.Trim() ?? string.Empty, string.Empty).Trim()
                        : string.Empty;

                var locality = new[] { "neighbourhood", "suburb", "quarter", "hamlet", "village" }
                    .Select(Read)
                    .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty;

                var road = Read("road");
                if (string.IsNullOrWhiteSpace(locality) && !string.IsNullOrWhiteSpace(road) && !HighwayCodeRegex.IsMatch(road))
                    locality = road;

                var town = new[] { "town", "city", "municipality", "county", "state_district" }
                    .Select(Read)
                    .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty;

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(locality)) parts.Add(locality);
                if (!string.IsNullOrWhiteSpace(town) && !parts.Contains(town, StringComparer.OrdinalIgnoreCase))
                    parts.Add(town);
                if (parts.Count > 0) return string.Join(", ", parts);
            }
            if (doc.RootElement.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String)
            {
                var txt = dn.GetString() ?? string.Empty;
                var segs = txt.Split(',').Select(s => AdminSuffixRegex.Replace(s.Trim(), string.Empty).Trim()).Where(s => s.Length > 0).Take(2);
                return string.Join(", ", segs);
            }
        }
        catch { }
        return string.Empty;
    }
}
