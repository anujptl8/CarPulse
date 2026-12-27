using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public static class GpxService
{
    public static string ExportGpx(TripEntry trip, IReadOnlyList<TripPoint> points, IReadOnlyList<PrivacyZone>? privacyZones = null)
    {
        var safePts = TripAnalyticsService.FilterPointsOutsidePrivacyZones(points, privacyZones);
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""");
        sb.AppendLine("""<gpx version="1.1" creator="Car Pulse" xmlns="http://www.topografix.com/GPX/1/1">""");
        sb.AppendLine("  <metadata>");
        sb.AppendLine($"    <name>{EscapeXml(string.IsNullOrWhiteSpace(trip.Title) ? "Car Pulse Trip" : trip.Title)}</name>");
        sb.AppendLine($"    <time>{trip.StartedAtUtc.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}</time>");
        sb.AppendLine("  </metadata>");
        sb.AppendLine("  <trk>");
        sb.AppendLine($"    <name>{EscapeXml(string.IsNullOrWhiteSpace(trip.Title) ? "Drive" : trip.Title)}</name>");
        sb.AppendLine("    <trkseg>");
        foreach (var p in safePts)
        {
            sb.Append($"      <trkpt lat=\"{p.Lat.ToString("0.######", CultureInfo.InvariantCulture)}\" lon=\"{p.Lon.ToString("0.######", CultureInfo.InvariantCulture)}\">");
            if (p.AltitudeM.HasValue)
                sb.Append($"<ele>{p.AltitudeM.Value.ToString("0.#", CultureInfo.InvariantCulture)}</ele>");
            sb.Append($"<time>{p.TimestampUtc.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}</time>");
            sb.AppendLine("</trkpt>");
        }
        sb.AppendLine("    </trkseg>");
        sb.AppendLine("  </trk>");
        sb.AppendLine("</gpx>");
        return sb.ToString();
    }

    public static (TripEntry Trip, List<TripPoint> Points) ImportGpx(string gpxXml, string vehicleId)
    {
        var doc = XDocument.Parse(gpxXml);
        var ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;

        var title = doc.Descendants(ns + "trk").Elements(ns + "name").FirstOrDefault()?.Value?.Trim()
                    ?? doc.Descendants(ns + "metadata").Elements(ns + "name").FirstOrDefault()?.Value?.Trim()
                    ?? "Imported GPX Trip";

        var points = new List<TripPoint>();
        foreach (var trkpt in doc.Descendants(ns + "trkpt"))
        {
            var latStr = trkpt.Attribute("lat")?.Value;
            var lonStr = trkpt.Attribute("lon")?.Value;
            if (!double.TryParse(latStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(lonStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var lon))
                continue;

            double? ele = null;
            var eleStr = trkpt.Element(ns + "ele")?.Value;
            if (double.TryParse(eleStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var eVal))
                ele = eVal;

            var timeStr = trkpt.Element(ns + "time")?.Value;
            var ts = DateTime.TryParse(timeStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsedTs)
                ? parsedTs.ToUniversalTime()
                : DateTime.UtcNow.AddSeconds(points.Count * 2);

            points.Add(new TripPoint
            {
                Lat = lat,
                Lon = lon,
                AltitudeM = ele,
                TimestampUtc = ts
            });
        }

        if (points.Count == 0)
            throw new InvalidDataException("No track points found in GPX file.");

        var cleaned = TripAnalyticsService.CleanPoints(points);
        for (int i = 1; i < cleaned.Count; i++)
        {
            var dt = (cleaned[i].TimestampUtc - cleaned[i - 1].TimestampUtc).TotalSeconds;
            if (dt > 0)
            {
                var d = TripAnalyticsService.HaversineMeters(cleaned[i - 1].Lat, cleaned[i - 1].Lon, cleaned[i].Lat, cleaned[i].Lon);
                cleaned[i].SpeedKmh = Math.Round((d / dt) * 3.6, 1);
            }
        }

        var startPlace = string.Empty;
        var endPlace = string.Empty;
        var arrowIdx = title.IndexOf('→');
        if (arrowIdx > 0)
        {
            startPlace = title[..arrowIdx].Trim();
            endPlace = title[(arrowIdx + 1)..].Trim();
        }
        else if (!string.IsNullOrWhiteSpace(title) &&
                 !string.Equals(title, "Imported GPX Trip", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(title, "Car Pulse Trip", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(title, "Drive", StringComparison.OrdinalIgnoreCase))
        {
            startPlace = title;
        }

        var metrics = TripAnalyticsService.AnalyzeTrack(cleaned);
        var trip = new TripEntry
        {
            VehicleId = vehicleId,
            StartPlace = startPlace,
            EndPlace = endPlace,
            Category = "Personal",
            StartedAtUtc = cleaned[0].TimestampUtc,
            EndedAtUtc = cleaned[^1].TimestampUtc,
            DistanceKm = metrics.DistanceKm,
            TotalSeconds = metrics.TotalSeconds,
            MovingSeconds = metrics.MovingSeconds,
            IdleSeconds = metrics.IdleSeconds,
            AvgSpeedKmh = metrics.AvgSpeedKmh,
            CruisingSpeedKmh = metrics.CruisingSpeedKmh,
            MaxSpeedKmh = metrics.MaxSpeedKmh,
            ElevationGainM = metrics.ElevationGainM,
            ElevationLossM = metrics.ElevationLossM,
            HardBrakes = metrics.Events.Count(e => e.Kind == TripEventKind.HardBrake),
            HardAccels = metrics.Events.Count(e => e.Kind == TripEventKind.HardAccel),
            StopCount = metrics.Stops.Count,
            FluidityScore = metrics.FluidityScore,
            StartLat = cleaned[0].Lat,
            StartLon = cleaned[0].Lon,
            EndLat = cleaned[^1].Lat,
            EndLon = cleaned[^1].Lon,
            RecordedViaGps = true,
            Source = "GPX"
        };
        return (trip, cleaned);
    }

    private static string EscapeXml(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");
}
