using System.Text.Json;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed record CatalogEngine(
    string Id,
    string Name,
    int? DisplacementCc,
    string Fuel,
    bool Turbo,
    bool MildHybrid,
    double? PowerPs,
    double? TorqueNm,
    string DriveType,
    double? OfficialEfficiency);

public sealed record CatalogVariant(
    string Id,
    string TrimName,
    string EngineId,
    string EngineName,
    string Fuel,
    string Transmission,
    double? PriceLakh,
    CatalogEngine? Engine)
{
    public string DisplayLabel
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(TrimName)) parts.Add(TrimName);
            if (!string.IsNullOrWhiteSpace(EngineName)) parts.Add(EngineName);
            if (!string.IsNullOrWhiteSpace(Transmission)) parts.Add(Transmission);
            if (PriceLakh is > 0) parts.Add($"₹{PriceLakh.Value:0.##}L");
            return string.Join(" · ", parts);
        }
    }
}

public sealed record CatalogModel(
    string Id,
    string Brand,
    string Name,
    string BodyType,
    string BodyStyle,
    int? Seats,
    double? FuelTankL,
    int? BootLitres,
    int? GroundClearanceMm,
    int? KerbWeightKg,
    int? WarrantyYears,
    int? WarrantyKm,
    List<CatalogVariant> Variants);

public sealed record CatalogDataset(
    string DataAsOf,
    string Attribution,
    List<CatalogModel> Models);

public static class IndianCarCatalogService
{
    public const string CatalogueUrl = "https://huggingface.co/datasets/variantwise/indian-cars-variants/raw/main/data/catalogue.json";
    public const string AttributionCredit = "Data: VariantWise (variantwise.com), CC BY 4.0";

    public static IReadOnlyDictionary<string, string[]> DefaultModelsByBrand { get; } = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Maruti Suzuki"] = ["Alto K10", "Baleno", "Brezza", "Celerio", "Dzire", "Eeco", "Ertiga", "Fronx", "Grand Vitara", "Invicto", "Jimny", "S-Presso", "Swift", "Victoris", "Wagon R", "XL6", "e Vitara"],
        ["Hyundai"] = ["Alcazar", "Aura", "Bayon", "Creta", "Creta Electric", "Creta N Line", "Exter", "Grand i10 Nios", "IONIQ 5", "Venue", "Venue N Line", "Verna", "i20", "i20 N Line"],
        ["Tata"] = ["Aeris", "Altroz", "Curvv", "Curvv EV", "Harrier", "Harrier EV", "Nexon", "Nexon EV", "Punch", "Punch EV", "Safari", "Sierra", "Sierra EV", "Tiago", "Tiago EV", "Tigor EV"],
        ["Mahindra"] = ["BE 6", "Bolero", "Bolero Neo", "Bolero Neo Plus", "Scorpio Classic", "Scorpio-N", "Thar OG", "Thar Roxx", "XEV 9S", "XEV 9e", "XUV 3XO", "XUV 3XO EV", "XUV 7XO"],
        ["Kia"] = ["Carens", "Carens Clavis", "Carens Clavis EV", "Carnival", "EV6", "EV9", "Seltos", "Sonet", "Sorento", "Syros", "Syros EV"],
        ["Toyota"] = ["Camry", "Fortuner", "Glanza", "Hilux", "Innova Crysta", "Innova Hycross", "Land Cruiser 300", "Rumion", "Urban Cruiser Hyryder", "Urban Cruiser Taisor", "Urban Cruiser eBella", "Vellfire"],
        ["Honda"] = ["Alpha", "Amaze", "Amaze - 2nd Gen", "City", "Elevate", "ZR-V"],
        ["Skoda"] = ["Kodiaq", "Kushaq", "Kylaq", "Slavia"],
        ["Volkswagen"] = ["Taigun", "Tayron", "Virtus"],
        ["MG"] = ["Astor", "Comet EV", "Cyberster", "Hector", "Hector Plus", "Hector Tomahawk EV", "Hector Tomahawk PHEV", "M9", "Majestor", "Windsor EV", "ZS EV"],
        ["Renault"] = ["Duster", "Kiger", "Kwid", "Triber"],
        ["Nissan"] = ["Gravite", "Magnite", "Tekton"],
        ["Citroen"] = ["AircrossX", "BasaltX", "C3X", "C5 Aircross", "eC3X"],
        ["Jeep"] = ["Compass", "Grand Cherokee", "Meridian", "Wrangler"],
        ["Audi"] = ["A4", "A6", "Q3", "Q5", "Q7", "Q8", "RS Q8", "SQ8"],
        ["BMW"] = ["2 Series Gran Coupe", "3 Series LWB", "5 Series LWB", "7 Series", "M2", "M340i", "M4", "M440i Convertible", "M5", "X1", "X1 LWB", "X3", "X5", "X6 M60i", "X7", "i5 LWB", "i5 M60", "i7", "i7 M70", "iX1 LWB"],
        ["BYD"] = ["ATTO 3", "SEAL", "SEALION 7", "eMAX 7"],
        ["Denza"] = ["D9", "Z9 GT"],
        ["JSW"] = ["Combat"],
        ["Land Rover"] = ["Defender 110", "Defender 130", "Defender 90", "Defender OCTA", "Discovery", "Discovery Sport", "Range Rover", "Range Rover Evoque", "Range Rover SV", "Range Rover SV SWB", "Range Rover Sport", "Range Rover Sport SV", "Range Rover Sport V8", "Range Rover V8", "Range Rover V8 SWB", "Range Rover Velar"],
        ["Lexus"] = ["ES 350h", "ES 500e", "LM 350h", "LX 500d", "NX 350h", "RX 350h", "RX 500h"],
        ["Mercedes-Benz"] = ["AMG A 45 S", "AMG C 43", "AMG CLE 53 Coupe", "AMG E 53", "AMG G 63", "AMG GLC 43 Coupe", "AMG GLE 53 Coupe", "AMG GT Coupe", "C-Class", "CLA", "CLE Cabriolet", "E-Class", "EQS SUV", "G-Class", "G-Class Electric", "GLA", "GLC", "GLC Electric", "GLE", "GLS", "Maybach EQS SUV", "Maybach GLS", "Maybach S-Class", "Maybach SL 680", "S-Class", "V-Class"],
        ["Mini"] = ["Cooper S", "Cooper S Convertible", "Cooper SE", "Countryman C", "Countryman Electric", "Countryman JCW All4"],
        ["Porsche"] = ["911", "Cayenne", "Cayenne Coupe", "Cayenne Electric", "Macan", "Macan Electric", "Panamera", "Taycan"],
        ["Tesla"] = ["Model Y", "Model Y L"],
        ["VinFast"] = ["VF 6", "VF 7", "VF MPV 7"],
        ["Volvo"] = ["EC40", "EX30", "EX90", "XC60", "XC90"]
    };

    public static IReadOnlyList<string> PopularBrandsOrdered { get; } =
    [
        "Maruti Suzuki", "Hyundai", "Tata", "Mahindra", "Kia", "Toyota", "Honda",
        "Skoda", "Volkswagen", "MG", "Renault", "Nissan", "Citroen", "Jeep",
        "Audi", "BMW", "BYD", "Denza", "JSW", "Land Rover", "Lexus",
        "Mercedes-Benz", "Mini", "Porsche", "Tesla", "VinFast", "Volvo"
    ];

    public static bool IsTrustedCatalogUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        return uri.Host.Equals("huggingface.co", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.Equals("variantwise.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".huggingface.co", StringComparison.OrdinalIgnoreCase);
    }

    public static CatalogDataset ParseCatalogueJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new CatalogDataset(string.Empty, AttributionCredit, []);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return new CatalogDataset(string.Empty, AttributionCredit, []);

        var dataAsOf = GetString(root, "dataAsOf");
        var attribution = AttributionCredit;
        if (root.TryGetProperty("attribution", out var attrEl) && attrEl.ValueKind == JsonValueKind.Object)
        {
            var credit = GetString(attrEl, "creditLine");
            if (!string.IsNullOrWhiteSpace(credit)) attribution = credit;
        }

        var models = new List<CatalogModel>();
        if (root.TryGetProperty("models", out var modelsEl) && modelsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in modelsEl.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object) continue;
                var engines = new Dictionary<string, CatalogEngine>(StringComparer.OrdinalIgnoreCase);
                if (m.TryGetProperty("engines", out var engEl) && engEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var e in engEl.EnumerateArray())
                    {
                        var eid = GetString(e, "id");
                        if (string.IsNullOrWhiteSpace(eid)) continue;
                        engines[eid] = new CatalogEngine(
                            eid,
                            GetString(e, "name"),
                            GetInt(e, "displacementCc"),
                            GetString(e, "fuel"),
                            GetBool(e, "turbo"),
                            GetBool(e, "mildHybrid"),
                            GetDouble(e, "powerPs"),
                            GetDouble(e, "torqueNm"),
                            GetString(e, "driveType"),
                            GetDouble(e, "officialEfficiency"));
                    }
                }

                var trimNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (m.TryGetProperty("trims", out var trEl) && trEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tr in trEl.EnumerateArray())
                    {
                        var tid = GetString(tr, "id");
                        if (!string.IsNullOrWhiteSpace(tid))
                            trimNames[tid] = GetString(tr, "name");
                    }
                }

                var variants = new List<CatalogVariant>();
                if (m.TryGetProperty("variants", out var varEl) && varEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var v in varEl.EnumerateArray())
                    {
                        var vid = GetString(v, "id");
                        var tid = GetString(v, "trimId");
                        var eid = GetString(v, "engineId");
                        engines.TryGetValue(eid, out var eng);
                        var trimName = trimNames.TryGetValue(tid, out var tn) ? tn : tid;
                        variants.Add(new CatalogVariant(
                            vid,
                            trimName,
                            eid,
                            eng?.Name ?? eid,
                            eng?.Fuel ?? string.Empty,
                            GetString(v, "transmission"),
                            GetDouble(v, "price"),
                            eng));
                    }
                }

                models.Add(new CatalogModel(
                    GetString(m, "id"),
                    GetString(m, "brand"),
                    GetString(m, "name"),
                    GetString(m, "bodyType"),
                    GetString(m, "bodyStyle"),
                    GetInt(m, "seats"),
                    GetDouble(m, "fuelTankL"),
                    GetInt(m, "bootLitres"),
                    GetInt(m, "groundClearanceMm"),
                    GetInt(m, "kerbWeightKg"),
                    GetInt(m, "warrantyYears"),
                    GetInt(m, "warrantyKm"),
                    variants));
            }
        }

        return new CatalogDataset(dataAsOf, attribution, models);
    }

    public static FuelType MapFuelType(string? rawFuel) => (rawFuel ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "diesel" => FuelType.Diesel,
        "cng" => FuelType.Cng,
        "lpg" => FuelType.Lpg,
        "electric" or "ev" => FuelType.Electric,
        _ => FuelType.Petrol
    };

    public static bool IsLikelyFactoryBiFuelCng(string? rawFuel) =>
        string.Equals(rawFuel?.Trim(), "cng", StringComparison.OrdinalIgnoreCase);

    public static VehicleType MapVehicleType(string? bodyStyle, string? bodyType)
    {
        var s = $"{bodyStyle} {bodyType}".ToLowerInvariant();
        if (s.Contains("suv") || s.Contains("truck") || s.Contains("pickup")) return VehicleType.SuvTruck;
        if (s.Contains("mpv") || s.Contains("van")) return VehicleType.Van;
        return VehicleType.Car;
    }

    public static string BuildSpecsSummary(CatalogModel model, CatalogVariant variant)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(variant.EngineName)) parts.Add(variant.EngineName);
        if (!string.IsNullOrWhiteSpace(variant.Transmission)) parts.Add(variant.Transmission);
        if (variant.Engine?.PowerPs is > 0) parts.Add($"{variant.Engine.PowerPs.Value:0.#} PS");
        if (variant.Engine?.TorqueNm is > 0) parts.Add($"{variant.Engine.TorqueNm.Value:0.#} Nm");
        if (variant.Engine?.OfficialEfficiency is > 0) parts.Add($"Claimed {variant.Engine.OfficialEfficiency.Value:0.#} km/L");
        if (model.FuelTankL is > 0) parts.Add($"Tank {model.FuelTankL.Value:0.#} L");
        if (model.BootLitres is > 0) parts.Add($"Boot {model.BootLitres.Value} L");
        if (model.Seats is > 0) parts.Add($"{model.Seats.Value}-seater");
        if (model.GroundClearanceMm is > 0) parts.Add($"GC {model.GroundClearanceMm.Value} mm");
        if (model.WarrantyYears is > 0 && model.WarrantyKm is > 0)
            parts.Add($"Warranty {model.WarrantyYears.Value} yr / {model.WarrantyKm.Value:N0} km");
        return string.Join(" · ", parts);
    }

    private static string GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? (p.GetString() ?? string.Empty).Trim()
            : string.Empty;

    private static int? GetInt(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) ? v : null;

    private static double? GetDouble(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var v) ? v : null;

    private static bool GetBool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;
}
