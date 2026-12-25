using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public sealed record ServiceScheduleTemplate(string Key, string CategoryId, string Title, double? IntervalKm, int? IntervalMonths, string Summary)
{
    public string FormatSummary(DistanceUnit unit)
    {
        if (!IntervalKm.HasValue && !IntervalMonths.HasValue) return Summary;
        var parts = new List<string>();
        if (IntervalKm.HasValue)
        {
            var disp = UnitConverter.FromKm(IntervalKm.Value, unit);
            parts.Add($"{disp:N0} {UnitConverter.DistanceLabel(unit)}");
        }
        if (IntervalMonths.HasValue)
            parts.Add($"{IntervalMonths.Value} months");
        return $"Every {string.Join(" or ", parts)}";
    }
}

public static class ServiceTemplates
{
    public static IReadOnlyList<ServiceScheduleTemplate> Defaults { get; } =
    [
        new("oil", "srv_oil", "Engine Oil & Filter", 10000, 12, "Every 10,000 km or 12 months"),
        new("air", "srv_filters", "Air & Cabin Filter", 15000, 12, "Every 15,000 km or 12 months"),
        new("align", "srv_alignment", "Wheel Alignment & Balancing", 10000, 6, "Every 10,000 km or 6 months"),
        new("rotate", "prt_tyres", "Tyre Rotation", 10000, 12, "Every 10,000 km or 12 months"),
        new("brake_fluid", "srv_coolant", "Brake Fluid Replacement", 40000, 24, "Every 40,000 km or 24 months"),
        new("coolant", "srv_coolant", "Coolant Flush", 40000, 36, "Every 40,000 km or 36 months"),
        new("ac", "srv_ac", "AC Service & Filter Check", 20000, 12, "Every 20,000 km or 12 months"),
        new("battery", "prt_battery", "Battery Health Check", null, 6, "Every 6 months"),
        new("wipers", "prt_wipers", "Wiper Blades Inspection", null, 12, "Every 12 months"),
        new("puc", "oth_emission", "PUC / Emission Renewal", null, 6, "Every 6 months"),
        new("ins", "oth_insurance", "Insurance Renewal", null, 12, "Every 12 months")
    ];
}

public sealed record TagEfficiencyStat(string Tag, int Count, double AvgKmPerLiter);

public static class ConditionAnalytics
{
    public static List<TagEfficiencyStat> ComputeByTag(IEnumerable<FuelEntry> entries)
    {
        var recalculated = FuelEfficiencyCalculator.Recalculate(entries);
        var map = new Dictionary<string, (double Dist, double Vol, int Count)>(StringComparer.OrdinalIgnoreCase);

        foreach (var e in recalculated)
        {
            if (e.ComputedSpanDistanceKm is not > 0 || e.ComputedSpanVolumeLiters is not > 0) continue;
            if (string.IsNullOrWhiteSpace(e.DrivingTags)) continue;

            var tags = e.DrivingTags
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var t in tags)
            {
                map.TryGetValue(t, out var cur);
                map[t] = (cur.Dist + e.ComputedSpanDistanceKm.Value, cur.Vol + e.ComputedSpanVolumeLiters.Value, cur.Count + 1);
            }
        }

        return map
            .Where(kv => kv.Value.Vol > 0)
            .Select(kv => new TagEfficiencyStat(kv.Key, kv.Value.Count, kv.Value.Dist / kv.Value.Vol))
            .OrderByDescending(s => s.Count)
            .ThenByDescending(s => s.AvgKmPerLiter)
            .ToList();
    }
}
