using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    CatalogEngine? Engine,
    bool IsHistorical = false,
    double? TankCapacityOverrideL = null,
    int? SeatsOverride = null,
    string TyreSize = "",
    string BatterySpec = "")
{
    public string NormalizedFuelLabel => IndianCarCatalogService.NormalizeFuelDisplay(Fuel);

    public string DisplayLabel
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(TrimName)) parts.Add(TrimName);
            if (!string.IsNullOrWhiteSpace(EngineName)) parts.Add(EngineName);
            if (!string.IsNullOrWhiteSpace(Transmission)) parts.Add(Transmission);
            if (PriceLakh is > 0) parts.Add($"₹{PriceLakh.Value:0.##}L");
            if (IsHistorical) parts.Add("Older");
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
    public const string DetailedSpecsCsvUrl = "https://raw.githubusercontent.com/sjdatascientist/indian-cars/main/cars_ds_final.csv";
    public const string HistoricalCsvUrl = "https://raw.githubusercontent.com/chandanverma07/DataSets/master/car%20details%20v4.csv";
    public const string AttributionCredit = "Data: VariantWise (CC BY 4.0) + India Specs Archives";

    private static readonly Regex CcRegex = new(@"(\d{3,4})\s*cc", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PowerRegex = new(@"(\d+(?:\.\d+)?)\s*(?:bhp|ps)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TorqueRegex = new(@"(\d+(?:\.\d+)?)\s*nm", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FirstNumberRegex = new(@"(\d+(?:\.\d+)?)", RegexOptions.Compiled);
    private static readonly Regex TyreCompactRegex = new(@"^(\d{3}/\d{2})\s*[rR]\s*(\d{2})", RegexOptions.Compiled);
    private static readonly Regex YearBracketRegex = new(@"\[\d{4}-\d{4}\]", RegexOptions.Compiled);

    // Aliases mapping older/historical model prefixes to their canonical family name.
    private static readonly (string AliasPrefix, string CanonicalModel)[] ModelAliases =
    [
        ("Vitara Brezza", "Brezza"),
        ("Swift Dzire", "Dzire"),
        ("Grand i10 Nios", "Grand i10 Nios"),
        ("Elite i20", "i20"),
        ("i20 Active", "i20"),
        ("Ecosport", "EcoSport"),
        ("Innova Crysta", "Innova Crysta"),
        ("Innova Hycross", "Innova Hycross"),
        ("Urban Cruiser Hyryder", "Urban Cruiser Hyryder"),
        ("Urban Cruiser Taisor", "Urban Cruiser Taisor"),
        ("Bolero Neo Plus", "Bolero Neo Plus"),
        ("Bolero Neo", "Bolero Neo"),
        ("Scorpio Classic", "Scorpio Classic"),
        ("Scorpio-N", "Scorpio-N"),
        ("Scorpio N", "Scorpio-N"),
        ("Thar Roxx", "Thar Roxx"),
        ("XUV 3XO", "XUV 3XO"),
        ("XUV 7XO", "XUV 7XO"),
        ("XUV300", "XUV300"),
        ("XUV500", "XUV500"),
        ("XUV700", "XUV700"),
        ("Wagon R", "Wagon R"),
        ("WagonR", "Wagon R"),
        ("Wagon", "Wagon R"),
        ("Xl6", "XL6"),
        ("Baleno Rs", "Baleno RS"),
        ("Alto 800", "Alto 800"),
        ("Alto K10", "Alto K10"),
        ("Grand Vitara", "Grand Vitara"),
        ("Grand i10", "Grand i10"),
        ("Creta N Line", "Creta N Line"),
        ("Creta Electric", "Creta Electric"),
        ("Venue N Line", "Venue N Line"),
        ("i20 N Line", "i20 N Line"),
        ("Hector Plus", "Hector Plus"),
        ("Land Cruiser", "Land Cruiser 300"),
        ("Range Rover Evoque", "Range Rover Evoque"),
        ("Range Rover Velar", "Range Rover Velar"),
        ("Range Rover Sport", "Range Rover Sport"),
        ("Range Rover", "Range Rover"),
        ("Discovery Sport", "Discovery Sport"),
        ("Grand Cherokee", "Grand Cherokee"),
        ("C5 Aircross", "C5 Aircross")
    ];

    public static IReadOnlyDictionary<string, string[]> DefaultModelsByBrand { get; } = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Maruti Suzuki"] = ["Alto 800", "Alto K10", "Baleno", "Brezza", "Celerio", "Ciaz", "Dzire", "Eeco", "Ertiga", "Fronx", "Grand Vitara", "Ignis", "Invicto", "Jimny", "Ritz", "S-Cross", "S-Presso", "SX4", "Swift", "Victoris", "Wagon R", "XL6", "e Vitara"],
        ["Hyundai"] = ["Alcazar", "Aura", "Bayon", "Creta", "Creta Electric", "Creta N Line", "Elantra", "Eon", "Exter", "Grand i10", "Grand i10 Nios", "IONIQ 5", "Santro", "Tucson", "Venue", "Venue N Line", "Verna", "Xcent", "i10", "i20", "i20 N Line"],
        ["Tata"] = ["Aeris", "Altroz", "Bolt", "Curvv", "Curvv EV", "Harrier", "Harrier EV", "Hexa", "Indica", "Indigo", "Nano", "Nexon", "Nexon EV", "Punch", "Punch EV", "Safari", "Sierra", "Sierra EV", "Tiago", "Tiago EV", "Tigor", "Tigor EV", "Zest"],
        ["Mahindra"] = ["BE 6", "Bolero", "Bolero Neo", "Bolero Neo Plus", "KUV100", "Marazzo", "Scorpio", "Scorpio Classic", "Scorpio-N", "TUV300", "Thar", "Thar OG", "Thar Roxx", "XEV 9S", "XEV 9e", "XUV 3XO", "XUV 3XO EV", "XUV 7XO", "XUV300", "XUV500", "XUV700"],
        ["Kia"] = ["Carens", "Carens Clavis", "Carens Clavis EV", "Carnival", "EV6", "EV9", "Seltos", "Sonet", "Sorento", "Syros", "Syros EV"],
        ["Toyota"] = ["Camry", "Corolla Altis", "Etios", "Etios Liva", "Fortuner", "Glanza", "Hilux", "Innova", "Innova Crysta", "Innova Hycross", "Land Cruiser 300", "Rumion", "Urban Cruiser", "Urban Cruiser Hyryder", "Urban Cruiser Taisor", "Urban Cruiser eBella", "Vellfire", "Yaris"],
        ["Honda"] = ["Alpha", "Amaze", "Amaze - 2nd Gen", "BR-V", "Brio", "CR-V", "City", "Civic", "Elevate", "Jazz", "Mobilio", "WR-V", "ZR-V"],
        ["Skoda"] = ["Kodiaq", "Kushaq", "Kylaq", "Octavia", "Rapid", "Slavia", "Superb"],
        ["Volkswagen"] = ["Ameo", "Jetta", "Passat", "Polo", "Taigun", "Tayron", "Tiguan", "Vento", "Virtus"],
        ["MG"] = ["Astor", "Comet EV", "Cyberster", "Gloster", "Hector", "Hector Plus", "Hector Tomahawk EV", "Hector Tomahawk PHEV", "M9", "Majestor", "Windsor EV", "ZS EV"],
        ["Renault"] = ["Captur", "Duster", "Kiger", "Kwid", "Lodgy", "Triber"],
        ["Nissan"] = ["Gravite", "Kicks", "Magnite", "Micra", "Sunny", "Tekton", "Terrano"],
        ["Ford"] = ["Aspire", "EcoSport", "Endeavour", "Fiesta", "Figo", "Freestyle"],
        ["Chevrolet"] = ["Beat", "Cruze", "Enjoy", "Sail", "Spark", "Tavera"],
        ["Fiat"] = ["Avventura", "Linea", "Punto"],
        ["Datsun"] = ["GO", "GO+", "redi-GO"],
        ["Citroen"] = ["AircrossX", "BasaltX", "C3X", "C5 Aircross", "eC3X"],
        ["Jeep"] = ["Compass", "Grand Cherokee", "Meridian", "Wrangler"],
        ["Isuzu"] = ["D-Max V-Cross", "MU-X"],
        ["Jaguar"] = ["F-Pace", "XE", "XF"],
        ["Mitsubishi"] = ["Outlander", "Pajero Sport"],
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
        "Skoda", "Volkswagen", "MG", "Renault", "Nissan", "Ford", "Chevrolet",
        "Fiat", "Datsun", "Citroen", "Jeep", "Isuzu", "Jaguar", "Mitsubishi",
        "Audi", "BMW", "BYD", "Denza", "JSW", "Land Rover", "Lexus",
        "Mercedes-Benz", "Mini", "Porsche", "Tesla", "VinFast", "Volvo"
    ];

    public static bool IsTrustedCatalogUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        return uri.Host.Equals("huggingface.co", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.Equals("variantwise.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".huggingface.co", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeBrand(string? raw)
    {
        var b = (raw ?? string.Empty).Trim();
        if (string.Equals(b, "MINI", StringComparison.OrdinalIgnoreCase)) return "Mini";
        if (string.Equals(b, "Maruti Suzuki R", StringComparison.OrdinalIgnoreCase)) return "Maruti Suzuki";
        if (string.Equals(b, "Land Rover Rover", StringComparison.OrdinalIgnoreCase)) return "Land Rover";
        if (string.Equals(b, "Bmw", StringComparison.OrdinalIgnoreCase)) return "BMW";
        if (string.Equals(b, "Mg", StringComparison.OrdinalIgnoreCase)) return "MG";
        if (string.Equals(b, "Dc", StringComparison.OrdinalIgnoreCase)) return "DC";
        if (string.Equals(b, "Icml", StringComparison.OrdinalIgnoreCase)) return "ICML";
        return b;
    }

    public static string NormalizeFuelDisplay(string? rawFuel)
    {
        var f = (rawFuel ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(f)) return "Other";
        if (f.Contains("cng")) return "CNG";
        if (f.Contains("lpg")) return "LPG";
        if (f.Contains("diesel")) return "Diesel";
        if (f.Contains("electric") || f == "ev") return "Electric";
        if (f.Contains("plug-in")) return "Plug-in Hybrid";
        if (f.Contains("hybrid")) return "Hybrid";
        if (f.Contains("petrol")) return "Petrol";
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(f);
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
                    NormalizeBrand(GetString(m, "brand")),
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

    public static List<CatalogModel> ParseHistoricalCsv(string csvText)
    {
        if (string.IsNullOrWhiteSpace(csvText)) return [];
        if (csvText[0] == '\uFEFF') csvText = csvText[1..];

        var lines = csvText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) return [];

        var headers = ParseCsvRow(lines[0]).Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Idx(string col) => headers.IndexOf(col.ToLowerInvariant());

        var iMake = Idx("Make");
        var iModel = Idx("Model");
        var iFuel = Idx("Fuel Type");
        var iTrans = Idx("Transmission");
        var iEngine = Idx("Engine");
        var iPower = Idx("Max Power");
        var iTorque = Idx("Max Torque");
        var iDrive = Idx("Drivetrain");
        var iSeats = Idx("Seating Capacity");
        var iTank = Idx("Fuel Tank Capacity");
        if (iMake < 0 || iModel < 0 || iFuel < 0) return [];

        var knownModels = DefaultModelsByBrand
            .SelectMany(kv => kv.Value.Select(m => (Brand: kv.Key, Name: m)))
            .ToList();

        var grouped = new Dictionary<string, CatalogModel>(StringComparer.OrdinalIgnoreCase);
        var seenVariants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int r = 1; r < lines.Length; r++)
        {
            var cols = ParseCsvRow(lines[r]);
            string Col(int idx) => idx >= 0 && idx < cols.Count ? cols[idx].Trim() : string.Empty;

            var brand = NormalizeBrand(Col(iMake));
            var fullModel = Col(iModel);
            var rawFuel = Col(iFuel);
            if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(fullModel) || string.IsNullOrWhiteSpace(rawFuel))
                continue;

            var (baseModel, trimName) = SplitHistoricalModelAndTrim(brand, fullModel, knownModels);
            if (string.IsNullOrWhiteSpace(baseModel)) continue;
            if (string.IsNullOrWhiteSpace(trimName)) trimName = fullModel;

            var trans = Col(iTrans);
            var fuelDisplay = NormalizeFuelDisplay(rawFuel);
            var dedupTrim = YearBracketRegex.Replace(trimName, "").Trim();
            var dedupKey = $"{brand}|{baseModel}|{dedupTrim}|{fuelDisplay}|{trans}";
            if (!seenVariants.Add(dedupKey)) continue;

            var engText = Col(iEngine);
            int? cc = ParseFirstInt(CcRegex, engText);
            double? ps = ParseFirstDouble(PowerRegex, Col(iPower));
            double? nm = ParseFirstDouble(TorqueRegex, Col(iTorque));
            double? tankL = double.TryParse(Col(iTank), NumberStyles.Any, CultureInfo.InvariantCulture, out var tk) && tk > 0 ? tk : null;
            int? seats = double.TryParse(Col(iSeats), NumberStyles.Any, CultureInfo.InvariantCulture, out var st) && st > 0 ? (int)Math.Round(st) : null;

            var modelKey = $"{brand}|{baseModel}";
            if (!grouped.TryGetValue(modelKey, out var modelObj))
            {
                modelObj = new CatalogModel(
                    $"hist-{brand.ToLowerInvariant().Replace(' ', '-')}-{baseModel.ToLowerInvariant().Replace(' ', '-')}",
                    brand,
                    baseModel,
                    string.Empty,
                    string.Empty,
                    seats,
                    tankL,
                    null,
                    null,
                    null,
                    null,
                    null,
                    []);
                grouped[modelKey] = modelObj;
            }

            var engLabel = cc.HasValue ? $"{cc.Value} cc {fuelDisplay}" : fuelDisplay;
            var eng = new CatalogEngine(
                $"hist-{cc ?? 0}-{fuelDisplay.ToLowerInvariant()}",
                engLabel,
                cc,
                fuelDisplay.ToLowerInvariant(),
                false,
                false,
                ps,
                nm,
                Col(iDrive),
                null);

            modelObj.Variants.Add(new CatalogVariant(
                $"hist-{modelObj.Variants.Count}",
                trimName,
                eng.Id,
                engLabel,
                rawFuel,
                trans,
                null,
                eng,
                IsHistorical: true,
                TankCapacityOverrideL: tankL,
                SeatsOverride: seats));
        }

        return grouped.Values.ToList();
    }

    public static List<CatalogModel> ParseDetailedSpecsCsv(string csvText)
    {
        if (string.IsNullOrWhiteSpace(csvText)) return [];
        if (csvText[0] == '\uFEFF') csvText = csvText[1..];

        var lines = csvText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) return [];

        var headers = ParseCsvRow(lines[0]).Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Idx(string col) => headers.IndexOf(col.ToLowerInvariant());

        var iMake = Idx("Make");
        var iModel = Idx("Model");
        var iVariant = Idx("Variant");
        var iFuel = Idx("Fuel_Type");
        var iType = Idx("Type");
        var iGears = Idx("Gears");
        var iDisp = Idx("Displacement");
        var iPower = Idx("Power");
        var iTorque = Idx("Torque");
        var iDrive = Idx("Drivetrain");
        var iSeats = Idx("Seating_Capacity");
        var iTank = Idx("Fuel_Tank_Capacity");
        var iArai = Idx("ARAI_Certified_Mileage");
        var iBoot = Idx("Boot_Space");
        var iGc = Idx("Ground_Clearance");
        var iFrontTyre = Idx("Front_Tyre_&_Rim");
        var iWheel = Idx("Wheels_Size");
        var iBody = Idx("Body_Type");
        var iBattery = Idx("Battery");
        if (iMake < 0 || iModel < 0 || iFuel < 0) return [];

        var knownModels = DefaultModelsByBrand
            .SelectMany(kv => kv.Value.Select(m => (Brand: kv.Key, Name: m)))
            .ToList();

        var grouped = new Dictionary<string, CatalogModel>(StringComparer.OrdinalIgnoreCase);
        var seenVariants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int r = 1; r < lines.Length; r++)
        {
            var cols = ParseCsvRow(lines[r]);
            string Col(int idx) => idx >= 0 && idx < cols.Count ? cols[idx].Trim() : string.Empty;

            var brand = NormalizeBrand(Col(iMake));
            var rawModel = Col(iModel);
            var rawVariant = Col(iVariant);
            var rawFuel = Col(iFuel);
            if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(rawModel) || string.IsNullOrWhiteSpace(rawFuel))
                continue;

            var (baseModel, modelExtra) = SplitHistoricalModelAndTrim(brand, rawModel, knownModels);
            if (string.IsNullOrWhiteSpace(baseModel)) continue;

            var trimName = string.IsNullOrWhiteSpace(rawVariant) ? modelExtra : rawVariant;
            if (string.IsNullOrWhiteSpace(trimName)) trimName = rawModel;

            var rawTrans = Col(iType);
            var gearsText = Col(iGears);
            var gears = ParseFirstInt(FirstNumberRegex, gearsText);
            var trans = FormatDetailedTransmission(trimName, rawTrans, gears);
            var fuelDisplay = NormalizeFuelDisplay(rawFuel);

            var dedupKey = $"{brand}|{baseModel}|{BuildVariantDedupKey(trimName, fuelDisplay, trans)}";
            if (!seenVariants.Add(dedupKey)) continue;

            int? cc = ParseFirstInt(CcRegex, Col(iDisp)) ?? ParseFirstInt(FirstNumberRegex, Col(iDisp));
            double? ps = ParseFirstDouble(PowerRegex, Col(iPower)) ?? ParseFirstDouble(FirstNumberRegex, Col(iPower));
            double? nm = ParseFirstDouble(TorqueRegex, Col(iTorque)) ?? ParseFirstDouble(FirstNumberRegex, Col(iTorque));
            double? tankL = ParseFirstDouble(FirstNumberRegex, Col(iTank));
            if (tankL is <= 0) tankL = null;
            int? seats = ParseFirstInt(FirstNumberRegex, Col(iSeats));
            if (seats is <= 0 or > 15) seats = null;
            int? boot = ParseFirstInt(FirstNumberRegex, Col(iBoot));
            if (boot is <= 0) boot = null;
            int? gc = ParseFirstInt(FirstNumberRegex, Col(iGc));
            if (gc is <= 0) gc = null;
            double? arai = ParseFirstDouble(FirstNumberRegex, Col(iArai));
            if (arai is <= 0 or > 100) arai = null;
            var tyre = NormalizeTyreSize(Col(iFrontTyre));
            if (string.IsNullOrWhiteSpace(tyre)) tyre = NormalizeTyreSize(Col(iWheel));
            var battery = Col(iBattery);
            var body = Col(iBody);

            var modelKey = $"{brand}|{baseModel}";
            if (!grouped.TryGetValue(modelKey, out var modelObj))
            {
                modelObj = new CatalogModel(
                    $"spec-{brand.ToLowerInvariant().Replace(' ', '-')}-{baseModel.ToLowerInvariant().Replace(' ', '-')}",
                    brand,
                    baseModel,
                    body,
                    body,
                    seats,
                    tankL,
                    boot,
                    gc,
                    null,
                    null,
                    null,
                    []);
                grouped[modelKey] = modelObj;
            }
            else
            {
                var updated = modelObj with
                {
                    BodyType = string.IsNullOrWhiteSpace(modelObj.BodyType) ? body : modelObj.BodyType,
                    BodyStyle = string.IsNullOrWhiteSpace(modelObj.BodyStyle) ? body : modelObj.BodyStyle,
                    Seats = modelObj.Seats ?? seats,
                    FuelTankL = modelObj.FuelTankL ?? tankL,
                    BootLitres = modelObj.BootLitres ?? boot,
                    GroundClearanceMm = modelObj.GroundClearanceMm ?? gc
                };
                grouped[modelKey] = updated;
                modelObj = updated;
            }

            var engLabel = cc.HasValue ? $"{cc.Value} cc {fuelDisplay}" : fuelDisplay;
            var eng = new CatalogEngine(
                $"spec-{cc ?? 0}-{fuelDisplay.ToLowerInvariant()}",
                engLabel,
                cc,
                fuelDisplay.ToLowerInvariant(),
                false,
                false,
                ps,
                nm,
                Col(iDrive),
                arai);

            modelObj.Variants.Add(new CatalogVariant(
                $"spec-{modelObj.Variants.Count}",
                trimName,
                eng.Id,
                engLabel,
                rawFuel,
                trans,
                null,
                eng,
                IsHistorical: true,
                TankCapacityOverrideL: tankL,
                SeatsOverride: seats,
                TyreSize: tyre,
                BatterySpec: battery));
        }

        return grouped.Values.ToList();
    }

    public static CatalogDataset MergeCatalogs(
        CatalogDataset? current,
        List<CatalogModel>? historicalModels,
        List<CatalogModel>? detailedModels = null)
    {
        var mergedMap = new Dictionary<string, CatalogModel>(StringComparer.OrdinalIgnoreCase);

        if (current != null)
        {
            foreach (var m in current.Models)
            {
                var key = $"{NormalizeBrand(m.Brand)}|{m.Name}";
                mergedMap[key] = new CatalogModel(
                    m.Id, NormalizeBrand(m.Brand), m.Name, m.BodyType, m.BodyStyle,
                    m.Seats, m.FuelTankL, m.BootLitres, m.GroundClearanceMm,
                    m.KerbWeightKg, m.WarrantyYears, m.WarrantyKm,
                    [.. m.Variants]);
            }
        }

        // Merge detailed spec sheet before historical used-car listings so richer rows (tyre size, boot, GC, ARAI) win.
        MergeModelList(mergedMap, detailedModels);
        MergeModelList(mergedMap, historicalModels);

        var asOf = current?.DataAsOf ?? string.Empty;
        var hasExtra = detailedModels is { Count: > 0 } || historicalModels is { Count: > 0 };
        var attribution = (current != null && hasExtra)
            ? AttributionCredit
            : current?.Attribution ?? (hasExtra ? "Data: India Specs Archives" : AttributionCredit);

        return new CatalogDataset(
            asOf,
            attribution,
            mergedMap.Values.OrderBy(m => m.Brand).ThenBy(m => m.Name).ToList());
    }

    private static void MergeModelList(Dictionary<string, CatalogModel> mergedMap, List<CatalogModel>? sourceModels)
    {
        if (sourceModels == null) return;
        foreach (var h in sourceModels)
        {
            var brand = NormalizeBrand(h.Brand);
            var key = $"{brand}|{h.Name}";
            if (mergedMap.TryGetValue(key, out var existing))
            {
                var updated = existing with
                {
                    BodyType = string.IsNullOrWhiteSpace(existing.BodyType) ? h.BodyType : existing.BodyType,
                    BodyStyle = string.IsNullOrWhiteSpace(existing.BodyStyle) ? h.BodyStyle : existing.BodyStyle,
                    Seats = existing.Seats ?? h.Seats,
                    FuelTankL = existing.FuelTankL ?? h.FuelTankL,
                    BootLitres = existing.BootLitres ?? h.BootLitres,
                    GroundClearanceMm = existing.GroundClearanceMm ?? h.GroundClearanceMm
                };
                mergedMap[key] = updated;

                var existingKeys = updated.Variants
                    .Select(v => BuildVariantDedupKey(v.TrimName, v.NormalizedFuelLabel, v.Transmission))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var hv in h.Variants)
                {
                    var vk = BuildVariantDedupKey(hv.TrimName, hv.NormalizedFuelLabel, hv.Transmission);
                    if (existingKeys.Add(vk))
                        updated.Variants.Add(hv);
                }
            }
            else
            {
                mergedMap[key] = new CatalogModel(
                    h.Id, brand, h.Name, h.BodyType, h.BodyStyle,
                    h.Seats, h.FuelTankL, h.BootLitres, h.GroundClearanceMm,
                    h.KerbWeightKg, h.WarrantyYears, h.WarrantyKm,
                    [.. h.Variants]);
            }
        }
    }

    public static (CatalogModel? Model, string InferredTrimHint) ResolveCatalogModel(CatalogDataset? dataset, string? make, string? model)
    {
        if (dataset == null || string.IsNullOrWhiteSpace(make) || string.IsNullOrWhiteSpace(model))
            return (null, string.Empty);

        var brand = NormalizeBrand(make);
        var trimmedModel = model.Trim();

        var exact = dataset.Models.FirstOrDefault(m =>
            string.Equals(NormalizeBrand(m.Brand), brand, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(m.Name, trimmedModel, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return (exact, string.Empty);

        var knownModels = DefaultModelsByBrand
            .SelectMany(kv => kv.Value.Select(m => (Brand: kv.Key, Name: m)))
            .ToList();
        var (baseModel, remainder) = SplitHistoricalModelAndTrim(brand, trimmedModel, knownModels);
        if (!string.IsNullOrWhiteSpace(baseModel))
        {
            var resolved = dataset.Models.FirstOrDefault(m =>
                string.Equals(NormalizeBrand(m.Brand), brand, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(m.Name, baseModel, StringComparison.OrdinalIgnoreCase));
            if (resolved != null) return (resolved, remainder);
        }

        // Longest prefix match against loaded catalog model names for this brand.
        var brandModels = dataset.Models
            .Where(m => string.Equals(NormalizeBrand(m.Brand), brand, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(m => m.Name.Length)
            .ToList();
        foreach (var bm in brandModels)
        {
            if (StartsWithToken(trimmedModel, bm.Name))
                return (bm, trimmedModel[bm.Name.Length..].Trim());
        }

        return (null, string.Empty);
    }

    public static CatalogVariant? FindBestVariantMatch(List<CatalogVariant> candidates, string? variantHint, string? transmissionHint)
    {
        if (candidates.Count == 0) return null;
        var normHint = NormalizeTrimToken(variantHint);
        var normTrans = NormalizeTransToken(transmissionHint);

        if (!string.IsNullOrWhiteSpace(normHint))
        {
            var exactBoth = candidates.FirstOrDefault(v =>
                string.Equals(NormalizeTrimToken(v.TrimName), normHint, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(normTrans) || string.Equals(NormalizeTransToken(v.Transmission), normTrans, StringComparison.OrdinalIgnoreCase)));
            if (exactBoth != null) return exactBoth;

            var exactTrim = candidates.FirstOrDefault(v =>
                string.Equals(NormalizeTrimToken(v.TrimName), normHint, StringComparison.OrdinalIgnoreCase));
            if (exactTrim != null) return exactTrim;

            // Match combined trim+transmission tokens (e.g. "Zdi AMT" matching "Zdi Ags" with "5AMT (AGS)").
            var hintWords = normHint.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var scored = candidates
                .Select(v =>
                {
                    var label = NormalizeTrimToken($"{v.TrimName} {v.Transmission}");
                    var score = hintWords.Count(w => label.Contains(w, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(normTrans) &&
                        string.Equals(NormalizeTransToken(v.Transmission), normTrans, StringComparison.OrdinalIgnoreCase))
                        score += 2;
                    return (Variant: v, Score: score);
                })
                .Where(x => x.Score >= hintWords.Length && x.Score > 0)
                .OrderByDescending(x => x.Score)
                .FirstOrDefault();
            if (scored.Variant != null) return scored.Variant;
        }

        return null;
    }

    private static string BuildVariantDedupKey(string trim, string fuelDisplay, string trans)
    {
        var t = NormalizeTrimToken(trim);
        var tr = NormalizeTransToken(trans);
        return $"{t}|{fuelDisplay}|{tr}";
    }

    private static string NormalizeTrimToken(string? trim)
    {
        if (string.IsNullOrWhiteSpace(trim)) return string.Empty;
        var s = YearBracketRegex.Replace(trim, " ");
        s = Regex.Replace(s, @"\bplus\b", "+", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s*\+\s*", "+ ");
        s = Regex.Replace(s, @"\b(ags|amt)\b", "amt", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+", " ").Trim().ToLowerInvariant();
        return s;
    }

    private static string NormalizeTransToken(string? trans)
    {
        var t = (trans ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(t)) return string.Empty;
        if (t.Contains("amt") || t.Contains("ags") || t.Contains("auto") || t.Contains("cvt") || t.Contains("dct") || t.Contains("dsg") || t.Contains("at"))
            return "auto";
        if (t.Contains("manual") || t.Contains("mt"))
            return "manual";
        return t;
    }

    private static string FormatDetailedTransmission(string trimName, string rawType, int? gears)
    {
        var hasAgs = Regex.IsMatch(trimName, @"\bags\b", RegexOptions.IgnoreCase);
        var hasAmt = Regex.IsMatch(trimName, @"\bamt\b", RegexOptions.IgnoreCase);
        var g = gears is > 0 and < 12 ? gears.Value.ToString() : string.Empty;
        if (hasAgs) return $"{g}AMT (AGS)";
        if (hasAmt) return $"{g}AMT";
        if (rawType.Contains("auto", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrEmpty(g) ? "Automatic" : $"{g}AT";
        if (rawType.Contains("manual", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrEmpty(g) ? "Manual" : $"{g}MT";
        return rawType;
    }

    private static string NormalizeTyreSize(string? raw)
    {
        var s = (raw ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var m = TyreCompactRegex.Match(s);
        return m.Success ? $"{m.Groups[1].Value} R{m.Groups[2].Value}" : s;
    }

    public static IReadOnlyList<string> GetAvailableFuels(CatalogModel? model)
    {
        if (model == null || model.Variants.Count == 0)
            return [];

        var order = new[] { "Petrol", "Diesel", "CNG", "LPG", "Hybrid", "Plug-in Hybrid", "Electric" };
        var present = model.Variants
            .Select(v => v.NormalizedFuelLabel)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return present
            .OrderBy(f =>
            {
                var idx = Array.FindIndex(order, o => string.Equals(o, f, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 ? idx : 99;
            })
            .ThenBy(f => f)
            .ToList();
    }

    public static List<CatalogVariant> FilterVariantsByFuel(CatalogModel? model, string? fuelFilter)
    {
        if (model == null) return [];
        if (string.IsNullOrWhiteSpace(fuelFilter) || string.Equals(fuelFilter, "All Fuels", StringComparison.OrdinalIgnoreCase))
            return model.Variants;

        return model.Variants
            .Where(v => string.Equals(v.NormalizedFuelLabel, fuelFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public static FuelType MapFuelType(string? rawFuel)
    {
        var f = (rawFuel ?? string.Empty).Trim().ToLowerInvariant();
        if (f.Contains("diesel")) return FuelType.Diesel;
        if (f.Contains("cng")) return FuelType.Cng;
        if (f.Contains("lpg")) return FuelType.Lpg;
        if (f.Contains("electric") || f == "ev") return FuelType.Electric;
        return FuelType.Petrol;
    }

    public static bool IsLikelyFactoryBiFuelCng(string? rawFuel) =>
        (rawFuel ?? string.Empty).Contains("cng", StringComparison.OrdinalIgnoreCase);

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
        if (!string.IsNullOrWhiteSpace(variant.TyreSize)) parts.Add($"Tyre {variant.TyreSize}");
        var tank = variant.TankCapacityOverrideL ?? model.FuelTankL;
        if (tank is > 0) parts.Add($"Tank {tank.Value:0.#} L");
        if (model.BootLitres is > 0) parts.Add($"Boot {model.BootLitres.Value} L");
        var seats = variant.SeatsOverride ?? model.Seats;
        if (seats is > 0) parts.Add($"{seats.Value}-seater");
        if (model.GroundClearanceMm is > 0) parts.Add($"GC {model.GroundClearanceMm.Value} mm");
        if (model.WarrantyYears is > 0 && model.WarrantyKm is > 0)
            parts.Add($"Warranty {model.WarrantyYears.Value} yr / {model.WarrantyKm.Value:N0} km");
        return string.Join(" · ", parts);
    }

    private static (string BaseModel, string TrimName) SplitHistoricalModelAndTrim(
        string brand,
        string fullModel,
        List<(string Brand, string Name)> knownModels)
    {
        var trimmed = fullModel.Trim();

        foreach (var (alias, canonical) in ModelAliases)
        {
            if (StartsWithToken(trimmed, alias))
                return (canonical, trimmed[alias.Length..].Trim());
        }

        var brandModels = knownModels
            .Where(k => string.Equals(k.Brand, brand, StringComparison.OrdinalIgnoreCase))
            .Select(k => k.Name)
            .OrderByDescending(n => n.Length)
            .ToList();

        foreach (var km in brandModels)
        {
            if (StartsWithToken(trimmed, km))
                return (km, trimmed[km.Length..].Trim());
        }

        var firstSpace = trimmed.IndexOf(' ');
        if (firstSpace < 0) return (trimmed, trimmed);
        return (trimmed[..firstSpace], trimmed[(firstSpace + 1)..].Trim());
    }

    private static bool StartsWithToken(string text, string prefix)
    {
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        if (text.Length == prefix.Length) return true;
        return text[prefix.Length] is ' ' or '-' or '/';
    }

    private static List<string> ParseCsvRow(string line)
    {
        var result = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    private static int? ParseFirstInt(Regex rx, string text)
    {
        var m = rx.Match(text);
        return m.Success && int.TryParse(m.Groups[1].Value, out var v) ? v : null;
    }

    private static double? ParseFirstDouble(Regex rx, string text)
    {
        var m = rx.Match(text);
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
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
