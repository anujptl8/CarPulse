using CarPulse.Core.Models;

namespace CarPulse.App.ViewModels;

public sealed class FuelListItem
{
    public string Id { get; init; } = string.Empty;
    public string MonthHeader { get; init; } = string.Empty;
    public bool HasMonthHeader => !string.IsNullOrWhiteSpace(MonthHeader);
    public string DateText { get; init; } = string.Empty;
    public string OdometerText { get; init; } = string.Empty;
    public string VolumeAndPriceText { get; init; } = string.Empty;
    public string TotalCostText { get; init; } = string.Empty;
    public string BadgeText { get; init; } = string.Empty;
    public Color BadgeBgColor { get; init; } = Colors.Transparent;
    public Color BadgeTextColor { get; init; } = Colors.White;
    public string MetaText { get; init; } = string.Empty;
    public bool HasMeta => !string.IsNullOrWhiteSpace(MetaText);
    public string DistanceText { get; init; } = string.Empty;
    public bool HasDistance => !string.IsNullOrWhiteSpace(DistanceText);
}

public sealed class ExpenseListItem
{
    public string Id { get; init; } = string.Empty;
    public string IconGlyph { get; init; } = "🔧";
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string CostText { get; init; } = string.Empty;
    public string MetaText { get; init; } = string.Empty;
    public bool HasMeta => !string.IsNullOrWhiteSpace(MetaText);
    public string GroupLabel { get; init; } = string.Empty;
    public Color GroupColor { get; init; } = Color.FromArgb("#38BDF8");
}

public sealed class TimelineListItem
{
    public string Id { get; init; } = string.Empty;
    public TimelineItemKind Kind { get; init; }
    public string MonthHeader { get; init; } = string.Empty;
    public bool HasMonthHeader => !string.IsNullOrWhiteSpace(MonthHeader);
    public DateTime OccurredAtUtc { get; init; }
    public string IconGlyph { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string PrimaryValue { get; init; } = string.Empty;
    public string SecondaryValue { get; init; } = string.Empty;
    public Color AccentColor { get; init; } = Color.FromArgb("#14B8A6");
}
