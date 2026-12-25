using System.Globalization;

namespace CarPulse.Core.Services;

/// <summary>
/// Locale-resilient numeric parser that distinguishes thousands separators ("1,234", "42,560", "1,23,456")
/// from European decimal commas ("12,5", "98,37").
/// </summary>
public static class NumberParser
{
    public static double? ParseFlexibleDouble(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var clean = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (clean.Length == 0) return null;

        var lastComma = clean.LastIndexOf(',');
        var lastDot = clean.LastIndexOf('.');

        if (lastComma >= 0 && lastDot >= 0)
        {
            // Whichever appears last is the decimal separator.
            clean = lastComma > lastDot
                ? clean.Replace(".", "").Replace(',', '.')
                : clean.Replace(",", "");
        }
        else if (lastComma >= 0)
        {
            var commaCount = clean.Count(c => c == ',');
            if (commaCount > 1)
            {
                clean = clean.Replace(",", "");
            }
            else
            {
                var left = clean[..lastComma].TrimStart('+', '-');
                var right = clean[(lastComma + 1)..];
                // Treat single comma followed by exactly 3 digits (with non-zero integer part) as thousands separator.
                clean = right.Length == 3 && left.Length >= 1 && left != "0"
                    ? clean.Replace(",", "")
                    : clean.Replace(',', '.');
            }
        }

        return double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) &&
               !double.IsNaN(val) && !double.IsInfinity(val)
            ? val
            : null;
    }
}
