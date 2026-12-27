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
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App/3.9 (https://github.com/anujptl8/CarPulse)");
    }

    /// <summary>
    /// Lookup order:
    /// 1) Local Saved Places (exact user names, works offline)
    /// 2) Privacy Zone names (local-only friendly label, never sent online)
    /// 3) Android built-in Geocoder (Google Play Services data on device)
    /// 4) Photon (OpenStreetMap + landmarks, free, no API key)
    /// 5) Nominatim zoom=16 fallback
    /// </summary>
    public static async Task<string> ResolveFriendlyPlaceAsync(
        double lat,
        double lon,
        IReadOnlyList<PrivacyZone>? privacyZones,
        bool lookupEnabled,
        IReadOnlyList<SavedPlace>? savedPlaces = null)
    {
        // 1. Saved Places (pick closest matching radius)
        if (savedPlaces is { Count: > 0 })
        {
            var match = savedPlaces
                .Where(p => p.RadiusMeters > 0 && !string.IsNullOrWhiteSpace(p.Name))
                .Select(p => (Place: p, Dist: TripAnalyticsService.HaversineMeters(lat, lon, p.Lat, p.Lon)))
                .Where(x => x.Dist <= x.Place.RadiusMeters)
                .OrderBy(x => x.Dist)
                .FirstOrDefault();
            if (match.Place != null)
                return match.Place.Name.Trim();
        }

        // 2. Privacy Zones (local-only label, skips all network calls)
        if (privacyZones != null)
        {
            foreach (var z in privacyZones)
            {
                if (z.RadiusMeters > 0 && TripAnalyticsService.HaversineMeters(lat, lon, z.Lat, z.Lon) <= z.RadiusMeters)
                    return string.IsNullOrWhiteSpace(z.Name) ? string.Empty : z.Name.Trim();
            }
        }

        if (!lookupEnabled) return string.Empty;

#if ANDROID
        var native = await TryAndroidGeocoderAsync(lat, lon);
        if (!string.IsNullOrWhiteSpace(native)) return native;
#endif

        var photon = await TryPhotonReverseAsync(lat, lon);
        if (!string.IsNullOrWhiteSpace(photon)) return photon;

        return await TryNominatimReverseAsync(lat, lon);
    }

#if ANDROID
    private static async Task<string> TryAndroidGeocoderAsync(double lat, double lon)
    {
        try
        {
            if (!global::Android.Locations.Geocoder.IsPresent) return string.Empty;
            var geocoder = new global::Android.Locations.Geocoder(Platform.AppContext, Java.Util.Locale.Default!);
            var tcs = new TaskCompletionSource<IList<global::Android.Locations.Address>?>(TaskCreationOptions.RunContinuationsAsynchronously);
            geocoder.GetFromLocation(lat, lon, 1, new GeocodeCallback(tcs));
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(5000));
            if (completed != tcs.Task) return string.Empty;
            var list = await tcs.Task;
            var addr = list?.FirstOrDefault();
            if (addr == null) return string.Empty;

            var locality = Clean(addr.SubLocality);
            if (string.IsNullOrWhiteSpace(locality))
            {
                var feat = Clean(addr.FeatureName);
                // Ignore bare house numbers or plus codes.
                if (!string.IsNullOrWhiteSpace(feat) && !feat.Contains('+') && !feat.All(c => char.IsDigit(c) || c is '-' or '/'))
                    locality = feat;
            }
            if (string.IsNullOrWhiteSpace(locality))
            {
                var thoroughfare = Clean(addr.Thoroughfare);
                if (!string.IsNullOrWhiteSpace(thoroughfare) && !HighwayCodeRegex.IsMatch(thoroughfare))
                    locality = thoroughfare;
            }

            var town = Clean(addr.Locality);
            if (string.IsNullOrWhiteSpace(town)) town = Clean(addr.SubAdminArea);

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(locality)) parts.Add(locality);
            if (!string.IsNullOrWhiteSpace(town) && !parts.Contains(town, StringComparer.OrdinalIgnoreCase))
                parts.Add(town);
            return string.Join(", ", parts);
        }
        catch
        {
            return string.Empty;
        }
    }

    private sealed class GeocodeCallback(TaskCompletionSource<IList<global::Android.Locations.Address>?> tcs)
        : Java.Lang.Object, global::Android.Locations.Geocoder.IGeocodeListener
    {
        public void OnGeocode(IList<global::Android.Locations.Address> addresses) => tcs.TrySetResult(addresses);
        public void OnError(string? errorMessage) => tcs.TrySetResult(null);
    }
#endif

    private static async Task<string> TryPhotonReverseAsync(double lat, double lon)
    {
        try
        {
            var url = $"https://photon.komoot.io/reverse?lat={lat.ToString("0.#####", CultureInfo.InvariantCulture)}&lon={lon.ToString("0.#####", CultureInfo.InvariantCulture)}";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return string.Empty;
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("features", out var feats) || feats.ValueKind != JsonValueKind.Array || feats.GetArrayLength() == 0)
                return string.Empty;
            if (!feats[0].TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Object)
                return string.Empty;

            string Read(string k) =>
                props.TryGetProperty(k, out var el) && el.ValueKind == JsonValueKind.String
                    ? Clean(el.GetString())
                    : string.Empty;

            var locality = new[] { "district", "locality", "name", "street" }
                .Select(Read)
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s) && !HighwayCodeRegex.IsMatch(s)) ?? string.Empty;
            var town = new[] { "city", "town", "county", "state" }
                .Select(Read)
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(locality)) parts.Add(locality);
            if (!string.IsNullOrWhiteSpace(town) && !parts.Contains(town, StringComparer.OrdinalIgnoreCase))
                parts.Add(town);
            return string.Join(", ", parts);
        }
        catch { return string.Empty; }
    }

    private static async Task<string> TryNominatimReverseAsync(double lat, double lon)
    {
        try
        {
            var url = $"https://nominatim.openstreetmap.org/reverse?format=json&zoom=16&addressdetails=1&lat={lat.ToString("0.#####", CultureInfo.InvariantCulture)}&lon={lon.ToString("0.#####", CultureInfo.InvariantCulture)}";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return string.Empty;
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("address", out var addr) && addr.ValueKind == JsonValueKind.Object)
            {
                string Read(string k) =>
                    addr.TryGetProperty(k, out var el) && el.ValueKind == JsonValueKind.String
                        ? Clean(el.GetString())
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
                var segs = txt.Split(',').Select(Clean).Where(s => s.Length > 0).Take(2);
                return string.Join(", ", segs);
            }
        }
        catch { }
        return string.Empty;
    }

    private static string Clean(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? string.Empty : AdminSuffixRegex.Replace(raw.Trim(), string.Empty).Trim();
}
