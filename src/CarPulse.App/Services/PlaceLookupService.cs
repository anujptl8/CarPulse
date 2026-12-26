using System.Globalization;
using System.Text.Json;
using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.App.Services;

public static class PlaceLookupService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    static PlaceLookupService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App/1.0 (https://github.com/anujptl8/CarPulse)");
    }

    public static async Task<string> ReverseGeocodeSafeAsync(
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
            var url = $"https://nominatim.openstreetmap.org/reverse?format=json&zoom=14&addressdetails=1&lat={lat.ToString("0.#####", CultureInfo.InvariantCulture)}&lon={lon.ToString("0.#####", CultureInfo.InvariantCulture)}";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return string.Empty;
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("address", out var addr) && addr.ValueKind == JsonValueKind.Object)
            {
                var parts = new List<string>();
                foreach (var key in new[] { "suburb", "neighbourhood", "road", "city", "town", "village", "state_district" })
                {
                    if (addr.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.String)
                    {
                        var val = el.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(val) && !parts.Contains(val, StringComparer.OrdinalIgnoreCase))
                            parts.Add(val);
                        if (parts.Count >= 2) break;
                    }
                }
                if (parts.Count > 0) return string.Join(", ", parts);
            }
            if (doc.RootElement.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String)
            {
                var txt = dn.GetString() ?? string.Empty;
                var segs = txt.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).Take(2);
                return string.Join(", ", segs);
            }
        }
        catch { }
        return string.Empty;
    }
}
