using System.Globalization;
using System.Text;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public static class CsvExportService
{
    public static string ExportFuelCsv(IEnumerable<FuelEntry> entries, AppSettings settings)
    {
        var sb = new StringBuilder();
        var distLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);
        var volLabel = UnitConverter.VolumeLabel(settings.VolumeUnit);
        var effLabel = UnitConverter.EfficiencyLabel(settings.EfficiencyUnit);

        sb.AppendLine(string.Join(",",
            "Date",
            Esc($"Odometer({distLabel})"),
            Esc($"Volume({volLabel})"),
            Esc($"PricePerUnit({settings.CurrencySymbol}/{volLabel})"),
            Esc($"TotalCost({settings.CurrencySymbol})"),
            "FullTank",
            "MissedFill",
            Esc($"Efficiency({effLabel})"),
            "Station",
            "FuelGrade",
            "Tags",
            "Payment",
            "Notes",
            "TankNumber"));

        foreach (var e in entries.OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.OdometerKm))
        {
            var local = e.OccurredAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var odo = UnitConverter.FromKm(e.OdometerKm, settings.DistanceUnit);
            var vol = UnitConverter.FromLiters(e.VolumeLiters, settings.VolumeUnit);
            var price = UnitConverter.ConvertPricePerLiterToDisplay(e.PricePerLiter, settings.VolumeUnit);
            var eff = UnitConverter.ConvertEfficiencyFromKmPerLiter(e.ComputedKmPerLiter, settings.EfficiencyUnit);

            sb.AppendLine(string.Join(",",
                Esc(local),
                Fmt(odo),
                Fmt(vol, "0.###"),
                Fmt(price, "0.###"),
                Fmt(e.TotalCost),
                e.IsFullTank ? "1" : "0",
                e.IsMissedFill ? "1" : "0",
                eff.HasValue ? Fmt(eff.Value) : "",
                Esc(e.StationName),
                Esc(e.FuelGrade),
                Esc(e.DrivingTags),
                Esc(e.PaymentMethod),
                Esc(e.Notes),
                (e.TankNumber <= 0 ? 1 : e.TankNumber).ToString(CultureInfo.InvariantCulture)));
        }

        return sb.ToString();
    }

    public static string ExportExpensesCsv(IEnumerable<ExpenseEntry> entries, AppSettings settings)
    {
        var sb = new StringBuilder();
        var distLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);

        sb.AppendLine(string.Join(",",
            "Date",
            "Group",
            "Category",
            "Title",
            Esc($"Odometer({distLabel})"),
            Esc($"PartsCost({settings.CurrencySymbol})"),
            Esc($"LaborCost({settings.CurrencySymbol})"),
            Esc($"TotalCost({settings.CurrencySymbol})"),
            "Vendor",
            "PartBrand",
            "PartNumber",
            "Notes"));

        foreach (var e in entries.OrderBy(x => x.OccurredAtUtc))
        {
            var local = e.OccurredAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var odo = e.OdometerKm.HasValue ? Fmt(UnitConverter.FromKm(e.OdometerKm.Value, settings.DistanceUnit)) : "";

            sb.AppendLine(string.Join(",",
                Esc(local),
                Esc(e.Group.ToString()),
                Esc(e.CategoryName),
                Esc(e.Title),
                odo,
                e.PartsCost.HasValue ? Fmt(e.PartsCost.Value) : "",
                e.LaborCost.HasValue ? Fmt(e.LaborCost.Value) : "",
                Fmt(e.TotalCost),
                Esc(e.VendorName),
                Esc(e.PartBrand),
                Esc(e.PartNumber),
                Esc(e.Notes)));
        }

        return sb.ToString();
    }

    private static string Fmt(double value, string format = "0.##") =>
        value.ToString(format, CultureInfo.InvariantCulture);

    private static string Esc(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}
