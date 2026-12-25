using System.Text.Json;
using CarPulse.Core.Models;

namespace CarPulse.App.Services;

public sealed record VinDecodeResult(
    bool Success,
    string Message,
    string Make = "",
    string Model = "",
    int? Year = null,
    FuelType? FuelType = null);

/// <summary>
/// Optional, non-blocking online helper. Never sends user logs, location, or identifiers.
/// When offline or disabled in settings, Car Pulse continues working seamlessly offline.
/// </summary>
public sealed class OnlineInfoService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    public bool IsConnected =>
        Connectivity.Current.NetworkAccess == NetworkAccess.Internet;

    public async Task<VinDecodeResult> DecodeVinAsync(string vin, bool onlineEnabled, CancellationToken ct = default)
    {
        if (!onlineEnabled)
            return new VinDecodeResult(false, "Online lookups are disabled in Settings.");

        var cleaned = (vin ?? string.Empty).Trim().ToUpperInvariant();
        if (cleaned.Length != 17)
            return new VinDecodeResult(false, "Enter a standard 17-character VIN to decode.");

        if (!IsConnected)
            return new VinDecodeResult(false, "You're offline. Connect to the internet to use VIN lookup.");

        try
        {
            // Free public NHTSA vPIC endpoint (HTTPS, no API key required).
            var url = $"https://vpic.nhtsa.dot.gov/api/vehicles/DecodeVinValues/{Uri.EscapeDataString(cleaned)}?format=json";
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
                return new VinDecodeResult(false, $"VIN service returned HTTP {(int)resp.StatusCode}.");

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("Results", out var results) || results.GetArrayLength() == 0)
                return new VinDecodeResult(false, "No vehicle details found for this VIN.");

            var row = results[0];
            var make = GetString(row, "Make");
            var model = GetString(row, "Model");
            var yearText = GetString(row, "ModelYear");
            var fuelPrimary = GetString(row, "FuelTypePrimary");

            int? year = int.TryParse(yearText, out var y) && y is >= 1900 and <= 2100 ? y : null;
            FuelType? fuel = fuelPrimary.ToLowerInvariant() switch
            {
                var s when s.Contains("diesel") => FuelType.Diesel,
                var s when s.Contains("electric") => FuelType.Electric,
                var s when s.Contains("cng") || s.Contains("natural gas") => FuelType.Cng,
                var s when s.Contains("lpg") || s.Contains("propane") => FuelType.Lpg,
                var s when s.Contains("gasoline") || s.Contains("petrol") => FuelType.Petrol,
                _ => null
            };

            if (string.IsNullOrWhiteSpace(make) && string.IsNullOrWhiteSpace(model) && !year.HasValue)
                return new VinDecodeResult(false, "VIN was not recognized by the public database.");

            return new VinDecodeResult(true, "Decoded online via NHTSA vPIC.", make, model, year, fuel);
        }
        catch (TaskCanceledException)
        {
            return new VinDecodeResult(false, "VIN lookup timed out. You can still enter details manually.");
        }
        catch (Exception ex)
        {
            return new VinDecodeResult(false, $"Lookup unavailable: {ex.Message}");
        }
    }

    private static string GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? string.Empty).Trim()
            : string.Empty;
}
