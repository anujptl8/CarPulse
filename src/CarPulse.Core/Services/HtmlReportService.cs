using System.Net;
using System.Text;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

/// <summary>
/// Generates a self-contained offline HTML report with clean @media print styling.
/// Opens in any Android viewer/browser and saves directly to PDF via Print -> Save as PDF.
/// </summary>
public static class HtmlReportService
{
    public static string GenerateVehicleReport(
        Vehicle vehicle,
        IEnumerable<FuelEntry> fuelEntries,
        IEnumerable<ExpenseEntry> expenses,
        IEnumerable<Reminder> reminders,
        AppSettings settings,
        DateTime nowUtc)
    {
        var rawCur = settings.CurrencySymbol;
        var cur = WebUtility.HtmlEncode(rawCur);
        var dLabel = UnitConverter.DistanceLabel(settings.DistanceUnit);
        var vLabel = UnitConverter.VolumeLabel(settings.VolumeUnit);

        var fuelList = FuelEfficiencyCalculator.Recalculate(fuelEntries);
        var expList = expenses.OrderByDescending(e => e.OccurredAtUtc).ToList();
        var summary = DashboardAggregator.Build(vehicle, fuelList, expList, DashboardPeriod.AllTime, nowUtc);
        var evalReminders = ReminderEvaluator.EvaluateAll(
            reminders,
            summary.LatestOdometerKm ?? vehicle.InitialOdometerKm,
            nowUtc,
            settings.DistanceUnit,
            settings.ReminderDueSoonKm,
            settings.ReminderDueSoonDays,
            summary.AvgDailyKm);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.AppendLine($"<title>Car Pulse Report — {Enc(vehicle.Name)}</title>");
        sb.AppendLine("""
<style>
  body { font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; color: #0f172a; margin: 24px; background: #fff; }
  h1 { margin: 0 0 4px; font-size: 24px; color: #0d9488; }
  h2 { margin: 24px 0 8px; font-size: 16px; border-bottom: 2px solid #e2e8f0; padding-bottom: 4px; }
  .sub { color: #475569; font-size: 13px; margin-bottom: 18px; }
  .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; margin-bottom: 18px; }
  .card { border: 1px solid #cbd5e1; border-radius: 10px; padding: 10px 12px; background: #f8fafc; }
  .card .k { font-size: 11px; text-transform: uppercase; color: #64748b; }
  .card .v { font-size: 18px; font-weight: 700; margin-top: 2px; }
  table { width: 100%; border-collapse: collapse; font-size: 12px; margin-top: 6px; }
  th, td { border-bottom: 1px solid #e2e8f0; padding: 6px 8px; text-align: left; vertical-align: top; }
  th { background: #f1f5f9; font-weight: 600; }
  .num { text-align: right; white-space: nowrap; }
  .overdue { color: #dc2626; font-weight: 700; }
  .soon { color: #d97706; font-weight: 700; }
  .ok { color: #16a34a; font-weight: 600; }
  .foot { margin-top: 28px; color: #64748b; font-size: 11px; }
  @media print { body { margin: 10mm; } h2 { page-break-after: avoid; } tr { page-break-inside: avoid; } }
</style>
</head><body>
""");

        sb.AppendLine($"<h1>Car Pulse · {Enc(vehicle.DisplayTitle)}</h1>");
        var meta = new List<string> { $"Generated {nowUtc.ToLocalTime():dd MMM yyyy HH:mm}" };
        if (!string.IsNullOrWhiteSpace(settings.OwnerName)) meta.Add($"Owner: {settings.OwnerName}");
        if (!string.IsNullOrWhiteSpace(vehicle.PlateNumber)) meta.Add($"Plate: {vehicle.PlateNumber}");
        if (!string.IsNullOrWhiteSpace(vehicle.Vin)) meta.Add($"VIN: {vehicle.Vin}");
        meta.Add($"Fuel: {vehicle.PrimaryFuelType}" + (vehicle.IsBiFuel && vehicle.SecondaryFuelType.HasValue ? $" + {vehicle.SecondaryFuelType}" : ""));
        sb.AppendLine($"<div class=\"sub\">{Enc(string.Join(" · ", meta))}</div>");

        var latestEff = UnitConverter.FormatEfficiency(summary.LatestKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals);
        var avgEff = summary.IsEstimatedAverage && summary.WeightedAvgKmPerLiter.HasValue
            ? $"~ {UnitConverter.FormatEfficiency(summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals)}"
            : UnitConverter.FormatEfficiency(summary.WeightedAvgKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals);
        var bestEff = UnitConverter.FormatEfficiency(summary.BestKmPerLiter, settings.EfficiencyUnit, settings.ShowThreeDecimals);
        var distDisp = UnitConverter.FromKm(summary.DistanceDrivenKm, settings.DistanceUnit);
        var costPerDist = summary.TotalCostPerKm.HasValue
            ? $"{rawCur}{UnitConverter.ConvertCostPerKmToDisplay(summary.TotalCostPerKm.Value, settings.DistanceUnit):0.00}/{dLabel}"
            : "—";

        sb.AppendLine("<div class=\"grid\">");
        AppendCard(sb, "Weighted Avg", avgEff);
        AppendCard(sb, "Latest / Best", $"{latestEff} / {bestEff}");
        AppendCard(sb, "Total Spent", $"{rawCur}{summary.TotalSpend:N2}");
        AppendCard(sb, "Fuel / Maint / Mods / Other", $"{rawCur}{summary.TotalFuelCost:N0} / {rawCur}{summary.TotalServiceCost + summary.TotalPartsCost:N0} / {rawCur}{summary.TotalUpgradeCost:N0} / {rawCur}{summary.TotalOtherCost:N0}");
        AppendCard(sb, $"Distance ({dLabel})", $"{distDisp:N0}");
        AppendCard(sb, $"Total Cost / {dLabel}", costPerDist);
        sb.AppendLine("</div>");

        if (vehicle.IsBiFuel)
        {
            sb.AppendLine("<h2>Bi-Fuel Tank Summary</h2><table><thead><tr><th>Tank</th><th>Fuel</th><th class=\"num\">Fills</th><th class=\"num\">Volume</th><th class=\"num\">Spend</th><th class=\"num\">Weighted Avg</th></tr></thead><tbody>");
            foreach (var tank in new[] { 1, 2 })
            {
                var tf = fuelList.Where(f => (f.TankNumber <= 0 ? 1 : f.TankNumber) == tank).ToList();
                var ts = DashboardAggregator.Build(vehicle, tf, [], DashboardPeriod.AllTime, nowUtc);
                var ft = tank == 1 ? vehicle.PrimaryFuelType.ToString() : (vehicle.SecondaryFuelType?.ToString() ?? "Secondary");
                sb.AppendLine($"<tr><td>Tank {tank}</td><td>{Enc(ft)}</td><td class=\"num\">{tf.Count}</td><td class=\"num\">{UnitConverter.FromLiters(ts.TotalFuelVolumeLiters, settings.VolumeUnit):0.##} {vLabel}</td><td class=\"num\">{cur}{ts.TotalFuelCost:N2}</td><td class=\"num\">{Enc(UnitConverter.FormatEfficiency(ts.WeightedAvgKmPerLiter, settings.EfficiencyUnit))}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        if (evalReminders.Count > 0)
        {
            sb.AppendLine("<h2>Active Reminders</h2><table><thead><tr><th>Item</th><th>Target</th><th>Status</th></tr></thead><tbody>");
            foreach (var r in evalReminders)
            {
                var cls = r.Status switch { ReminderStatus.Overdue => "overdue", ReminderStatus.DueSoon => "soon", _ => "ok" };
                var target = new List<string>();
                if (r.Reminder.NextDueOdometerKm.HasValue)
                    target.Add($"{UnitConverter.FromKm(r.Reminder.NextDueOdometerKm.Value, settings.DistanceUnit):N0} {dLabel}");
                if (r.Reminder.NextDueDateUtc.HasValue)
                    target.Add(r.Reminder.NextDueDateUtc.Value.ToLocalTime().ToString("dd MMM yyyy"));
                sb.AppendLine($"<tr><td>{Enc(r.Reminder.Title)}</td><td>{Enc(string.Join(" · ", target))}</td><td class=\"{cls}\">{Enc(r.StatusText)}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        sb.AppendLine($"<h2>Fuel Refill Log ({fuelList.Count})</h2><table><thead><tr><th>Date</th><th class=\"num\">Odo ({dLabel})</th><th class=\"num\">Vol ({vLabel})</th><th class=\"num\">Total</th><th class=\"num\">Efficiency</th><th>Station / Notes</th></tr></thead><tbody>");
        foreach (var f in fuelList)
        {
            var eff = f.IsChainBreak ? "Missed reset"
                : f.IsEfficiencyPending ? "Partial"
                : f.ComputedKmPerLiter.HasValue ? UnitConverter.FormatEfficiency(f.ComputedKmPerLiter, settings.EfficiencyUnit)
                : "Baseline";
            var extra = string.Join(" · ", new[] { f.StationName, f.FuelGrade, f.DrivingTags, f.Notes }.Where(s => !string.IsNullOrWhiteSpace(s)));
            sb.AppendLine($"<tr><td>{f.OccurredAtUtc.ToLocalTime():dd MMM yyyy HH:mm}</td><td class=\"num\">{UnitConverter.FromKm(f.OdometerKm, settings.DistanceUnit):N0}</td><td class=\"num\">{UnitConverter.FromLiters(f.VolumeLiters, settings.VolumeUnit):0.##}</td><td class=\"num\">{cur}{f.TotalCost:N2}</td><td class=\"num\">{Enc(eff)}</td><td>{Enc(extra)}</td></tr>");
        }
        sb.AppendLine("</tbody></table>");

        sb.AppendLine($"<h2>Service, Parts &amp; Expenses ({expList.Count})</h2><table><thead><tr><th>Date</th><th>Group</th><th>Title / Category</th><th class=\"num\">Odo</th><th class=\"num\">Cost</th><th>Vendor / Warranty / Notes</th></tr></thead><tbody>");
        foreach (var e in expList)
        {
            var odoTxt = e.OdometerKm.HasValue ? $"{UnitConverter.FromKm(e.OdometerKm.Value, settings.DistanceUnit):N0} {dLabel}" : "—";
            var extraParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(e.VendorName)) extraParts.Add(e.VendorName);
            if (!string.IsNullOrWhiteSpace(e.PartBrand)) extraParts.Add(e.PartBrand);
            if (!string.IsNullOrWhiteSpace(e.PartNumber)) extraParts.Add($"#{e.PartNumber}");
            if (e.WarrantyExpiryUtc.HasValue) extraParts.Add($"Warranty {e.WarrantyExpiryUtc.Value.ToLocalTime():MMM yyyy}");
            if (!string.IsNullOrWhiteSpace(e.Notes)) extraParts.Add(e.Notes);
            sb.AppendLine($"<tr><td>{e.OccurredAtUtc.ToLocalTime():dd MMM yyyy}</td><td>{e.Group}</td><td>{Enc(e.Title)}<br><small>{Enc(e.CategoryName)}</small></td><td class=\"num\">{Enc(odoTxt)}</td><td class=\"num\">{cur}{e.TotalCost:N2}</td><td>{Enc(string.Join(" · ", extraParts))}</td></tr>");
        }
        sb.AppendLine("</tbody></table>");

        sb.AppendLine("<div class=\"foot\">Generated offline by Car Pulse. Use Print → Save as PDF to archive or share.</div></body></html>");
        return sb.ToString();
    }

    private static void AppendCard(StringBuilder sb, string label, string value) =>
        sb.AppendLine($"<div class=\"card\"><div class=\"k\">{Enc(label)}</div><div class=\"v\">{Enc(value)}</div></div>");

    private static string Enc(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
}
