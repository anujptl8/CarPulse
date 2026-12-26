using System.Globalization;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed class CsvImportResult
{
    public List<FuelEntry> FuelEntries { get; init; } = [];
    public List<ExpenseEntry> ExpenseEntries { get; init; } = [];
    public int SkippedDuplicates { get; init; }
    public int SkippedInvalidRows { get; init; }
    public string DetectedFormat { get; init; } = "CSV";
}

/// <summary>
/// Resilient importer supporting both Car Pulse exported CSVs and common
/// multi-section fuel-log CSV exports (with "## Log" / "## Costs" headers).
/// </summary>
public static class CsvImportService
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm",
        "yyyy-MM-dd",
        "dd-MM-yyyy HH:mm",
        "dd-MM-yyyy",
        "dd/MM/yyyy HH:mm",
        "dd/MM/yyyy",
        "MM/dd/yyyy HH:mm",
        "MM/dd/yyyy",
        "d/M/yyyy",
        "d.M.yyyy"
    ];

    public static CsvImportResult ImportCsv(
        string csvText,
        string vehicleId,
        AppSettings settings,
        IEnumerable<FuelEntry>? existingFuel = null,
        IEnumerable<ExpenseEntry>? existingExpenses = null)
    {
        if (string.IsNullOrWhiteSpace(csvText))
            return new CsvImportResult { DetectedFormat = "Empty" };

        // Strip UTF-8 BOM if present
        if (csvText[0] == '\uFEFF') csvText = csvText[1..];

        var lines = SplitCsvRecords(csvText);
        var existingFuelList = existingFuel?.ToList() ?? [];
        var existingExpList = existingExpenses?.ToList() ?? [];

        var importedFuel = new List<FuelEntry>();
        var importedExp = new List<ExpenseEntry>();
        int duplicates = 0;
        int invalid = 0;

        string section = "auto";
        char delim = DetectDelimiter(lines);
        string[]? rawHeaders = null;
        string[]? headers = null;
        bool isMultiSection = lines.Any(l => l.TrimStart('"', ' ').StartsWith("## ", StringComparison.OrdinalIgnoreCase));

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            var unquotedStart = trimmed.TrimStart('"');
            if (unquotedStart.StartsWith("## ", StringComparison.Ordinal))
            {
                var marker = unquotedStart.Trim('"', ' ').ToLowerInvariant();
                if (marker.Contains("log") && !marker.Contains("trip"))
                {
                    section = "fuel";
                    rawHeaders = null;
                    headers = null;
                }
                else if (marker.Contains("cost") || marker.Contains("service") || marker.Contains("expense"))
                {
                    section = "expense";
                    rawHeaders = null;
                    headers = null;
                }
                else
                {
                    section = "skip";
                    rawHeaders = null;
                    headers = null;
                }
                continue;
            }

            if (section == "skip") continue;

            var cols = ParseCsvLine(rawLine, delim);
            if (cols.Count == 0) continue;

            if (headers == null)
            {
                rawHeaders = cols.ToArray();
                headers = cols.Select(NormalizeHeader).ToArray();
                if (section == "auto")
                {
                    if (HasAny(headers, "volume", "fuel", "liters", "fulltank", "full"))
                        section = "fuel";
                    else if (HasAny(headers, "category", "partscost", "laborcost", "costtitle", "group"))
                        section = "expense";
                    else
                        section = "skip";
                }
                continue;
            }

            if (section == "fuel")
            {
                var entry = ParseFuelRow(cols, headers, rawHeaders ?? [], vehicleId, settings);
                if (entry == null)
                {
                    invalid++;
                    continue;
                }

                var isDup = existingFuelList.Concat(importedFuel).Any(e =>
                    Math.Abs((e.OccurredAtUtc - entry.OccurredAtUtc).TotalMinutes) <= 1.0 &&
                    Math.Abs(e.OdometerKm - entry.OdometerKm) <= 0.1 &&
                    Math.Abs(e.VolumeLiters - entry.VolumeLiters) <= 0.05);

                if (isDup)
                {
                    duplicates++;
                    continue;
                }

                importedFuel.Add(entry);
            }
            else if (section == "expense")
            {
                var entry = ParseExpenseRow(cols, headers, rawHeaders ?? [], vehicleId, settings);
                if (entry == null)
                {
                    invalid++;
                    continue;
                }

                var isDup = existingExpList.Concat(importedExp).Any(e =>
                    Math.Abs((e.OccurredAtUtc - entry.OccurredAtUtc).TotalMinutes) <= 1.0 &&
                    Math.Abs(e.TotalCost - entry.TotalCost) <= 0.05 &&
                    string.Equals(e.Title, entry.Title, StringComparison.OrdinalIgnoreCase));

                if (isDup)
                {
                    duplicates++;
                    continue;
                }

                importedExp.Add(entry);
            }
        }

        return new CsvImportResult
        {
            FuelEntries = importedFuel,
            ExpenseEntries = importedExp,
            SkippedDuplicates = duplicates,
            SkippedInvalidRows = invalid,
            DetectedFormat = isMultiSection ? "Multi-section CSV" : "Flat CSV"
        };
    }

    private static FuelEntry? ParseFuelRow(List<string> cols, string[] headers, string[] rawHeaders, string vehicleId, AppSettings settings)
    {
        var dateText = Get(cols, headers, "date", "data", "datetime");
        var odoVal = ParseNum(Get(cols, headers, "odometer", "odo", "odometerkm", "odometermi"));
        var volVal = ParseNum(Get(cols, headers, "volume", "fuel", "volumel", "volumegal", "liters"));

        if (!TryParseDate(dateText, out var occurredUtc) || !odoVal.HasValue || odoVal.Value < 0 || !volVal.HasValue || volVal.Value <= 0)
            return null;

        var pricePerUnit = ParseNum(Get(cols, headers, "priceperunit", "volumeprice", "unitprice", "priceperl"));
        var totalCost = ParseNum(Get(cols, headers, "totalcost", "price", "cost", "total"));

        // Handle "Price" column ambiguity: if both VolumePrice and Price exist, Price is total cost.
        if (pricePerUnit is < 0 || totalCost is < 0)
            return null;
        if (!totalCost.HasValue && pricePerUnit.HasValue)
            totalCost = Math.Round(volVal.Value * pricePerUnit.Value, 2);
        if (!pricePerUnit.HasValue && totalCost.HasValue && volVal.Value > 0)
            pricePerUnit = Math.Round(totalCost.Value / volVal.Value, 3);
        if (!totalCost.HasValue) totalCost = 0;
        if (!pricePerUnit.HasValue) pricePerUnit = 0;

        var fullRaw = Get(cols, headers, "fulltank", "full", "isfulltank");
        var missedRaw = Get(cols, headers, "missedfill", "missed", "missedfillup");
        var tankRaw = Get(cols, headers, "tanknumber", "tankid", "tank");

        var isFull = string.IsNullOrWhiteSpace(fullRaw) ? true : ParseBool(fullRaw);
        var isMissed = ParseBool(missedRaw);
        var tankNum = int.TryParse(tankRaw, out var tn) && tn == 2 ? 2 : 1;

        var distUnit = DetectDistanceUnit(headers, rawHeaders, settings.DistanceUnit);
        var volUnit = DetectVolumeUnit(headers, rawHeaders, settings.VolumeUnit);

        var volLiters = UnitConverter.ToLiters(volVal.Value, volUnit);
        var pricePerLiter = UnitConverter.ConvertPricePerDisplayToLiter(pricePerUnit.Value, volUnit);
        var odoKm = UnitConverter.ToKm(odoVal.Value, distUnit);

        var station = Get(cols, headers, "station", "stationname", "vendor", "gasstation");
        var grade = Get(cols, headers, "fuelgrade", "fueltype", "grade");
        var tags = Get(cols, headers, "tags", "drivingtags");
        if (string.IsNullOrWhiteSpace(tags))
        {
            var tagParts = new List<string>();
            var city = ParseNum(Get(cols, headers, "city"));
            var hwy = ParseNum(Get(cols, headers, "highway"));
            if (city is > 0) tagParts.Add($"City {city:0}%");
            if (hwy is > 0) tagParts.Add($"Highway {hwy:0}%");
            tags = string.Join(", ", tagParts);
        }

        return new FuelEntry
        {
            VehicleId = vehicleId,
            TankNumber = tankNum,
            OccurredAtUtc = occurredUtc,
            OdometerKm = odoKm,
            VolumeLiters = Math.Round(volLiters, 4),
            PricePerLiter = Math.Round(pricePerLiter, 4),
            TotalCost = Math.Round(totalCost.Value, 2),
            IsFullTank = isFull,
            IsMissedFill = isMissed,
            StationName = station,
            FuelGrade = grade,
            DrivingTags = tags,
            PaymentMethod = Get(cols, headers, "payment", "paymentmethod"),
            Notes = Get(cols, headers, "notes", "note", "comment")
        };
    }

    private static ExpenseEntry? ParseExpenseRow(List<string> cols, string[] headers, string[] rawHeaders, string vehicleId, AppSettings settings)
    {
        var dateText = Get(cols, headers, "date", "data");
        var totalCost = ParseNum(Get(cols, headers, "totalcost", "cost", "price", "amount"));
        if (!TryParseDate(dateText, out var occurredUtc) || !totalCost.HasValue || totalCost.Value < 0)
            return null;

        var title = Get(cols, headers, "title", "costtitle", "name", "description");
        var catName = Get(cols, headers, "category", "categoryname", "costtypeid", "type");
        var groupText = Get(cols, headers, "group");
        var group = groupText.ToLowerInvariant() switch
        {
            "part" or "parts" => ExpenseGroup.Part,
            "upgrade" or "upgrades" or "mod" or "mods" => ExpenseGroup.Upgrade,
            "other" => ExpenseGroup.Other,
            _ => InferGroup(catName + " " + title)
        };

        var odoRaw = ParseNum(Get(cols, headers, "odometer", "odo", "odometerkm", "odometermi"));
        var distUnit = DetectDistanceUnit(headers, rawHeaders, settings.DistanceUnit);

        var partsCost = ParseNum(Get(cols, headers, "partscost"));
        var laborCost = ParseNum(Get(cols, headers, "laborcost"));
        if (partsCost is < 0 || laborCost is < 0)
            return null;

        return new ExpenseEntry
        {
            VehicleId = vehicleId,
            Group = group,
            CategoryName = string.IsNullOrWhiteSpace(catName) ? group.ToString() : catName,
            Title = string.IsNullOrWhiteSpace(title) ? (string.IsNullOrWhiteSpace(catName) ? "Imported Expense" : catName) : title,
            OccurredAtUtc = occurredUtc,
            OdometerKm = odoRaw.HasValue ? UnitConverter.ToKm(odoRaw.Value, distUnit) : null,
            PartsCost = partsCost,
            LaborCost = laborCost,
            TotalCost = Math.Round(totalCost.Value, 2),
            VendorName = Get(cols, headers, "vendor", "vendorname", "garage", "place"),
            PartBrand = Get(cols, headers, "partbrand", "brand"),
            PartNumber = Get(cols, headers, "partnumber", "partno"),
            Notes = Get(cols, headers, "notes", "note", "comment")
        };
    }

    private static ExpenseGroup InferGroup(string text)
    {
        var t = text.ToLowerInvariant();
        if (t.Contains("dashcam") || t.Contains("seat cover") || t.Contains("alloy") || t.Contains("ppf") || t.Contains("ceramic") || t.Contains("amplifier") || t.Contains("woofer") || t.Contains("spoiler") || t.Contains("sunfilm") || t.Contains("upgrade") || t.Contains("mod "))
            return ExpenseGroup.Upgrade;
        if (t.Contains("battery") || t.Contains("tyre") || t.Contains("tire") || t.Contains("brake") || t.Contains("wiper") || t.Contains("bulb") || t.Contains("part") || t.Contains("clutch") || t.Contains("belt"))
            return ExpenseGroup.Part;
        if (t.Contains("insurance") || t.Contains("parking") || t.Contains("toll") || t.Contains("tax") || t.Contains("fine") || t.Contains("registration") || t.Contains("rto") || t.Contains("emission") || t.Contains("puc"))
            return ExpenseGroup.Other;
        return ExpenseGroup.Service;
    }

    private static char DetectDelimiter(List<string> lines)
    {
        foreach (var l in lines)
        {
            if (string.IsNullOrWhiteSpace(l) || l.TrimStart('"', ' ').StartsWith("## ")) continue;
            var commas = l.Count(c => c == ',');
            var semis = l.Count(c => c == ';');
            if (semis > commas) return ';';
            return ',';
        }
        return ',';
    }

    private static DistanceUnit DetectDistanceUnit(string[] headers, string[] rawHeaders, DistanceUnit fallback)
    {
        for (int i = 0; i < headers.Length && i < rawHeaders.Length; i++)
        {
            if (headers[i] is "odometermi") return DistanceUnit.Miles;
            if (headers[i] is "odometerkm") return DistanceUnit.Kilometers;
            if (headers[i] is "odometer" or "odo")
            {
                var raw = rawHeaders[i].ToLowerInvariant();
                if (raw.Contains("(mi") || raw.Contains("mile")) return DistanceUnit.Miles;
                if (raw.Contains("(km") || raw.Contains("kilometer")) return DistanceUnit.Kilometers;
            }
        }
        return fallback;
    }

    private static VolumeUnit DetectVolumeUnit(string[] headers, string[] rawHeaders, VolumeUnit fallback)
    {
        for (int i = 0; i < headers.Length && i < rawHeaders.Length; i++)
        {
            if (headers[i] is "volumel" or "liters") return VolumeUnit.Liters;
            if (headers[i] is "volumegal") return VolumeUnit.UsGallons;
            if (headers[i] is "volume" or "fuel")
            {
                var raw = rawHeaders[i].ToLowerInvariant();
                if (raw.Contains("imp gal") || raw.Contains("uk gal")) return VolumeUnit.UkGallons;
                if (raw.Contains("(gal") || raw.Contains("gallon")) return VolumeUnit.UsGallons;
                if (raw.Contains("(l)") || raw.Contains("(l ") || raw.Contains("liter") || raw.Contains("litre")) return VolumeUnit.Liters;
            }
        }
        return fallback;
    }

    private static List<string> SplitCsvRecords(string text)
    {
        var records = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                {
                    sb.Append("\"\"");
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                    sb.Append(c);
                }
            }
            else if (!inQuotes && (c == '\r' || c == '\n'))
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                records.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        if (sb.Length > 0) records.Add(sb.ToString());
        return records;
    }

    private static List<string> ParseCsvLine(string line, char delimiter)
    {
        var result = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == delimiter && !inQuotes)
            {
                result.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        result.Add(sb.ToString().Trim());
        return result;
    }

    private static string NormalizeHeader(string raw)
    {
        var h = raw.Trim().Trim('"').ToLowerInvariant();
        var parenIdx = h.IndexOf('(');
        if (parenIdx > 0) h = h[..parenIdx];
        return new string(h.Where(char.IsLetterOrDigit).ToArray());
    }

    private static bool HasAny(string[] headers, params string[] keys) =>
        keys.Any(k => headers.Contains(k, StringComparer.Ordinal));

    private static string Get(List<string> cols, string[] headers, params string[] keys)
    {
        foreach (var k in keys)
        {
            var idx = Array.IndexOf(headers, k);
            if (idx >= 0 && idx < cols.Count)
                return cols[idx].Trim();
        }
        return string.Empty;
    }

    private static double? ParseNum(string s) => NumberParser.ParseFlexibleDouble(s);

    private static bool ParseBool(string s)
    {
        var t = s.Trim().ToLowerInvariant();
        return t is "1" or "true" or "yes" or "y";
    }

    private static bool TryParseDate(string s, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var cleaned = s.Trim();
        if (DateTime.TryParseExact(cleaned, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt) ||
            DateTime.TryParse(cleaned, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
        {
            utc = DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();
            return true;
        }
        return false;
    }
}
