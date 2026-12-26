using System.Text.Json;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed record OnlineManualLink(string Title, string Source, string Url, string Subtitle = "");

public static class VehicleManualService
{
    public static IReadOnlyDictionary<string, string> OfficialPortalsByBrand { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Maruti Suzuki"] = "https://www.marutisuzuki.com/support/car-manuals",
            ["Hyundai"] = "https://www.hyundai.com/in/en/connect-to-service/hyundai-service/owners-manual",
            ["Tata"] = "https://cars.tatamotors.com/",
            ["Mahindra"] = "https://owner-manual.withyouhamesha.com/",
            ["Toyota"] = "https://www.toyotabharat.com/service/owners-manual.cshtml",
            ["Honda"] = "https://www.hondacarindia.com/owners-manual",
            ["Kia"] = "https://www.kia.com/in/en/owners/manual/browsing.html",
            ["Skoda"] = "https://www.skoda-auto.co.in/",
            ["Volkswagen"] = "https://www.volkswagen.co.in/",
            ["MG"] = "https://www.mgmotor.co.in/",
            ["Renault"] = "https://www.user-manual.renault.com/",
            ["Nissan"] = "https://www.nissan.in/owners/owners-manual.html",
            ["Ford"] = "https://www.india.ford.com/content/ford/in/en_in/home/owner/owner-dashboard.html"
        };

    public static string? GetOfficialPortalUrl(string? make)
    {
        if (string.IsNullOrWhiteSpace(make)) return null;
        return OfficialPortalsByBrand.TryGetValue(make.Trim(), out var url) ? url : null;
    }

    public static string BuildVehicleQueryLabel(Vehicle vehicle)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(vehicle.Make)) parts.Add(vehicle.Make.Trim());
        if (!string.IsNullOrWhiteSpace(vehicle.Model)) parts.Add(vehicle.Model.Trim());
        if (!string.IsNullOrWhiteSpace(vehicle.Variant)) parts.Add(vehicle.Variant.Trim());
        if (vehicle.Year.HasValue) parts.Add(vehicle.Year.Value.ToString());
        return parts.Count > 0 ? string.Join(" ", parts) : vehicle.Name;
    }

    public static string BuildWebManualSearchUrl(Vehicle vehicle)
    {
        var label = BuildVehicleQueryLabel(vehicle);
        var query = $"{label} owners manual PDF";
        return $"https://www.google.com/search?q={Uri.EscapeDataString(query)}";
    }

    public static string BuildArchiveOrgSearchUrl(Vehicle vehicle)
    {
        var make = (vehicle.Make ?? string.Empty).Trim();
        var model = (vehicle.Model ?? string.Empty).Trim();
        string q;
        if (!string.IsNullOrWhiteSpace(make) && !string.IsNullOrWhiteSpace(model))
            q = $"(\"{make}\" AND \"{model}\") AND (\"owner manual\" OR \"owners manual\" OR \"service manual\" OR \"workshop manual\") AND mediatype:texts";
        else if (!string.IsNullOrWhiteSpace(model))
            q = $"\"{model}\" AND (\"owner manual\" OR \"service manual\") AND mediatype:texts";
        else
            q = $"\"{vehicle.Name}\" AND (\"owner manual\" OR \"service manual\") AND mediatype:texts";

        return $"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(q)}&fl[]=identifier,title,year,downloads&rows=8&page=1&output=json";
    }

    public static List<OnlineManualLink> ParseArchiveOrgResults(string json)
    {
        var results = new List<OnlineManualLink>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("response", out var resp) ||
                !resp.TryGetProperty("docs", out var docs) ||
                docs.ValueKind != JsonValueKind.Array)
                return results;

            foreach (var d in docs.EnumerateArray())
            {
                if (d.ValueKind != JsonValueKind.Object) continue;
                var id = d.TryGetProperty("identifier", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString()?.Trim()
                    : null;
                var title = d.TryGetProperty("title", out var tEl) && tEl.ValueKind == JsonValueKind.String
                    ? tEl.GetString()?.Trim()
                    : id;

                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title)) continue;

                var year = string.Empty;
                if (d.TryGetProperty("year", out var yEl))
                {
                    if (yEl.ValueKind == JsonValueKind.Number && yEl.TryGetInt32(out var yi)) year = yi.ToString();
                    else if (yEl.ValueKind == JsonValueKind.String) year = yEl.GetString()?.Trim() ?? string.Empty;
                }

                var sub = string.IsNullOrWhiteSpace(year) ? "Internet Archive" : $"Internet Archive · {year}";
                results.Add(new OnlineManualLink(title, "Internet Archive", $"https://archive.org/details/{Uri.EscapeDataString(id)}", sub));
            }
        }
        catch { }

        return results;
    }

    public static bool IsSafeHttpsUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}
