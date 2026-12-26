namespace CarPulse.Core.Models;

public sealed class PlannerTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public PlannerStatus Status { get; set; } = PlannerStatus.ToDo;
    public PlannerPriority Priority { get; set; } = PlannerPriority.Medium;
    public ExpenseGroup TargetGroup { get; set; } = ExpenseGroup.Service;
    public double? EstimatedCost { get; set; }
    public DateTime? TargetDateUtc { get; set; }
    public double? TargetOdometerKm { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}

public sealed class ChecklistItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = string.Empty;
    public bool IsChecked { get; set; }
}

public sealed class Checklist
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string VehicleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = "✓";
    public List<ChecklistItem> Items { get; set; } = [];
    public DateTime? LastCompletedAtUtc { get; set; }
    public double? LastCompletedOdometerKm { get; set; }
    public int CompletedCount { get; set; }
    public bool IsBuiltIn { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public static class ChecklistDefaults
{
    public static List<Checklist> CreateForVehicle(string vehicleId) =>
    [
        new()
        {
            Id = $"chk_trip_{vehicleId}",
            VehicleId = vehicleId,
            Title = "Long Highway Trip",
            Subtitle = "Quick safety walk-around before driving out of town",
            IconGlyph = "🛣",
            IsBuiltIn = true,
            Items = MakeItems(
                "Check cold tyre pressure (all 4 + spare)",
                "Check engine oil level",
                "Check coolant and windshield washer fluid",
                "Test brake feel and parking brake",
                "Inspect headlights, brake lights, indicators & wipers",
                "Check FASTag balance",
                "Carry RC, Insurance, PUC & Driving License",
                "Pack warning triangle, jack & wheel spanner",
                "First-aid kit and drinking water",
                "Phone mount and car charger")
        },
        new()
        {
            Id = $"chk_monsoon_{vehicleId}",
            VehicleId = vehicleId,
            Title = "Monsoon Prep",
            Subtitle = "Get ready for wet roads and heavy rain",
            IconGlyph = "🌧",
            IsBuiltIn = true,
            Items = MakeItems(
                "Inspect wiper blades and refill washer fluid",
                "Check tyre tread depth (safe >= 3 mm)",
                "Test rear defogger and AC demisting",
                "Check brake pad bite and rotors",
                "Inspect headlights and fog lamps",
                "Check door & boot rubber weather seals",
                "Clean cowl drain holes and underbody check",
                "Inspect battery terminals for corrosion")
        },
        new()
        {
            Id = $"chk_summer_{vehicleId}",
            VehicleId = vehicleId,
            Title = "Summer / Heat Check",
            Subtitle = "Keep cooling, AC and tyres healthy in hot weather",
            IconGlyph = "☀",
            IsBuiltIn = true,
            Items = MakeItems(
                "Test AC cooling and check cabin air filter",
                "Inspect coolant level and radiator hoses",
                "Set cold tyre pressure (avoid overinflation)",
                "Check battery health and fluid level",
                "Inspect engine oil level and condition",
                "Pack sunshade for parked windshield")
        },
        new()
        {
            Id = $"chk_service_{vehicleId}",
            VehicleId = vehicleId,
            Title = "Before Service Center",
            Subtitle = "Avoid surprises when dropping off your vehicle",
            IconGlyph = "🧰",
            IsBuiltIn = true,
            Items = MakeItems(
                "Take quick walk-around photos and odometer photo",
                "Remove valuables and spare cash from cabin",
                "List any strange noises, rattles or warning lights",
                "Check pending Maintenance Reminders",
                "Ask for written estimate before work begins",
                "Request old replaced parts back (or photos)",
                "Save final itemized invoice in Car Pulse")
        },
        new()
        {
            Id = $"chk_kit_{vehicleId}",
            VehicleId = vehicleId,
            Title = "Emergency & Glovebox Kit",
            Subtitle = "Essentials that should always stay in the car",
            IconGlyph = "🩹",
            IsBuiltIn = true,
            Items = MakeItems(
                "Portable tyre inflator / puncture kit",
                "Jumper cables",
                "Tow rope & flashlight / headlamp",
                "First-aid kit",
                "Microfiber cloth & glass cleaner",
                "Basic tool kit & spare fuses",
                "RSA and insurer helpline saved in Vehicle Specs")
        }
    ];

    private static List<ChecklistItem> MakeItems(params string[] labels) =>
        labels.Select(t => new ChecklistItem { Text = t }).ToList();
}
