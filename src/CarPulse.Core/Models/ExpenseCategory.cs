namespace CarPulse.Core.Models;

public sealed class ExpenseCategory
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ExpenseGroup Group { get; set; }
    public string Name { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = "🔧";
    public bool IsBuiltIn { get; set; }
    public int SortOrder { get; set; }

    public static List<ExpenseCategory> CreateDefaults() =>
    [
        // Service / Maintenance
        new() { Id = "srv_oil", Group = ExpenseGroup.Service, Name = "Engine Oil & Filter", IconGlyph = "🛢", IsBuiltIn = true, SortOrder = 10 },
        new() { Id = "srv_general", Group = ExpenseGroup.Service, Name = "Periodic Service", IconGlyph = "🔧", IsBuiltIn = true, SortOrder = 20 },
        new() { Id = "srv_filters", Group = ExpenseGroup.Service, Name = "Air / Cabin / Fuel Filter", IconGlyph = "💨", IsBuiltIn = true, SortOrder = 30 },
        new() { Id = "srv_alignment", Group = ExpenseGroup.Service, Name = "Wheel Alignment & Balancing", IconGlyph = "⚖", IsBuiltIn = true, SortOrder = 40 },
        new() { Id = "srv_coolant", Group = ExpenseGroup.Service, Name = "Coolant / Brake Fluid", IconGlyph = "💧", IsBuiltIn = true, SortOrder = 50 },
        new() { Id = "srv_ac", Group = ExpenseGroup.Service, Name = "AC Service", IconGlyph = "❄", IsBuiltIn = true, SortOrder = 60 },
        new() { Id = "srv_wash", Group = ExpenseGroup.Service, Name = "Wash & Detailing", IconGlyph = "✨", IsBuiltIn = true, SortOrder = 70 },
        new() { Id = "srv_inspection", Group = ExpenseGroup.Service, Name = "Inspection / Checkup", IconGlyph = "🩺", IsBuiltIn = true, SortOrder = 80 },
        new() { Id = "srv_other", Group = ExpenseGroup.Service, Name = "Other Service", IconGlyph = "🔧", IsBuiltIn = true, SortOrder = 90 },

        // Parts Replaced
        new() { Id = "prt_battery", Group = ExpenseGroup.Part, Name = "Battery", IconGlyph = "🔋", IsBuiltIn = true, SortOrder = 110 },
        new() { Id = "prt_tyres", Group = ExpenseGroup.Part, Name = "Tyres", IconGlyph = "⭕", IsBuiltIn = true, SortOrder = 120 },
        new() { Id = "prt_brakes", Group = ExpenseGroup.Part, Name = "Brake Pads / Rotors", IconGlyph = "🛑", IsBuiltIn = true, SortOrder = 130 },
        new() { Id = "prt_wipers", Group = ExpenseGroup.Part, Name = "Wipers", IconGlyph = "🌧", IsBuiltIn = true, SortOrder = 140 },
        new() { Id = "prt_lights", Group = ExpenseGroup.Part, Name = "Bulbs / Lights", IconGlyph = "💡", IsBuiltIn = true, SortOrder = 150 },
        new() { Id = "prt_clutch", Group = ExpenseGroup.Part, Name = "Clutch / Gearbox", IconGlyph = "⚙", IsBuiltIn = true, SortOrder = 160 },
        new() { Id = "prt_suspension", Group = ExpenseGroup.Part, Name = "Suspension / Steering", IconGlyph = "🪛", IsBuiltIn = true, SortOrder = 170 },
        new() { Id = "prt_belts", Group = ExpenseGroup.Part, Name = "Belts / Spark Plugs", IconGlyph = "🔩", IsBuiltIn = true, SortOrder = 180 },
        new() { Id = "prt_other", Group = ExpenseGroup.Part, Name = "Other Part", IconGlyph = "📦", IsBuiltIn = true, SortOrder = 190 },

        // Other Expenses
        new() { Id = "oth_insurance", Group = ExpenseGroup.Other, Name = "Insurance", IconGlyph = "🛡", IsBuiltIn = true, SortOrder = 210 },
        new() { Id = "oth_reg", Group = ExpenseGroup.Other, Name = "Registration / Road Tax", IconGlyph = "📄", IsBuiltIn = true, SortOrder = 220 },
        new() { Id = "oth_emission", Group = ExpenseGroup.Other, Name = "PUC / Emission Test", IconGlyph = "🌿", IsBuiltIn = true, SortOrder = 230 },
        new() { Id = "oth_parking", Group = ExpenseGroup.Other, Name = "Parking", IconGlyph = "🅿", IsBuiltIn = true, SortOrder = 240 },
        new() { Id = "oth_toll", Group = ExpenseGroup.Other, Name = "Tolls / FASTag", IconGlyph = "🛣", IsBuiltIn = true, SortOrder = 250 },
        new() { Id = "oth_accessory", Group = ExpenseGroup.Other, Name = "Accessories", IconGlyph = "🎧", IsBuiltIn = true, SortOrder = 260 },
        new() { Id = "oth_fine", Group = ExpenseGroup.Other, Name = "Fines / Fees", IconGlyph = "⚠", IsBuiltIn = true, SortOrder = 270 },
        new() { Id = "oth_misc", Group = ExpenseGroup.Other, Name = "Miscellaneous", IconGlyph = "🧾", IsBuiltIn = true, SortOrder = 280 },

        // Upgrades / Mods
        new() { Id = "upg_audio", Group = ExpenseGroup.Upgrade, Name = "Audio / Infotainment", IconGlyph = "🔊", IsBuiltIn = true, SortOrder = 310 },
        new() { Id = "upg_dashcam", Group = ExpenseGroup.Upgrade, Name = "Dashcam / Electronics", IconGlyph = "📷", IsBuiltIn = true, SortOrder = 320 },
        new() { Id = "upg_interior", Group = ExpenseGroup.Upgrade, Name = "Interior / Seat Covers", IconGlyph = "💺", IsBuiltIn = true, SortOrder = 330 },
        new() { Id = "upg_exterior", Group = ExpenseGroup.Upgrade, Name = "Exterior / PPF / Ceramic", IconGlyph = "🚘", IsBuiltIn = true, SortOrder = 340 },
        new() { Id = "upg_lighting", Group = ExpenseGroup.Upgrade, Name = "Lighting Upgrades", IconGlyph = "🔦", IsBuiltIn = true, SortOrder = 350 },
        new() { Id = "upg_wheels", Group = ExpenseGroup.Upgrade, Name = "Wheels / Alloys", IconGlyph = "🛞", IsBuiltIn = true, SortOrder = 360 },
        new() { Id = "upg_perf", Group = ExpenseGroup.Upgrade, Name = "Performance / Suspension", IconGlyph = "⚡", IsBuiltIn = true, SortOrder = 370 },
        new() { Id = "upg_other", Group = ExpenseGroup.Upgrade, Name = "Other Upgrade / Mod", IconGlyph = "🛠", IsBuiltIn = true, SortOrder = 380 }
    ];
}
