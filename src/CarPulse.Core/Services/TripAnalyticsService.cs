using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public static class TripAnalyticsService
{
    private const double EarthRadiusM = 6_371_000.0;
    private const double GravityMps2 = 9.80665;
    private const string FreeMapTileUrl = "https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}";
    private const string DarkTileFilterCss = ".leaflet-tile-pane { filter: invert(96%) hue-rotate(180deg) brightness(88%) contrast(90%) saturate(65%); }";

    private static readonly Regex OverDistRegex = new(@"\b(?:over|above|more than|>|>=)\s*(\d+(?:\.\d+)?)\s*(?:km|kms|mi)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UnderDistRegex = new(@"\b(?:under|below|less than|<|<=)\s*(\d+(?:\.\d+)?)\s*(?:km|kms|mi)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DayMonthRegex = new(@"\b(\d{1,2})\s+(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static readonly string[] DefaultTags = ["Commute", "Errand", "Road Trip", "Work", "Personal"];

    public static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = DegToRad(lat2 - lat1);
        var dLon = DegToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(DegToRad(lat1)) * Math.Cos(DegToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0, 1 - a)));
        return EarthRadiusM * c;
    }

    private static double DegToRad(double deg) => deg * Math.PI / 180.0;

    public static List<TripPoint> CleanPoints(IReadOnlyList<TripPoint> raw)
    {
        if (raw.Count == 0) return [];
        var sorted = raw
            .Where(p => double.IsFinite(p.Lat) && double.IsFinite(p.Lon) && Math.Abs(p.Lat) <= 90 && Math.Abs(p.Lon) <= 180)
            .OrderBy(p => p.TimestampUtc)
            .ToList();

        if (sorted.Count == 0) return [];

        var cleaned = new List<TripPoint>(sorted.Count);
        foreach (var p in sorted)
        {
            // Drop coarse cell/Wi-Fi fixes that cause wild speed & distance jumps.
            if (p.AccuracyM is > 40) continue;
            if (cleaned.Count > 0)
            {
                var prev = cleaned[^1];
                var dt = (p.TimestampUtc - prev.TimestampUtc).TotalSeconds;
                if (dt <= 0.1) continue;
                var dist = HaversineMeters(prev.Lat, prev.Lon, p.Lat, p.Lon);
                var impliedKmh = (dist / dt) * 3.6;
                // Drop GPS teleport glitches and short-window jumps.
                if (impliedKmh > 180 && dist > 40) continue;
                if (dt <= 4.0 && dist > 15 && impliedKmh > 120) continue;
            }
            cleaned.Add(p);
        }

        // If every single point was coarse (> 40m), keep the least-coarse subset instead of wiping the track.
        if (cleaned.Count == 0)
            return sorted.Where(p => (p.AccuracyM ?? 0) <= 85).ToList();

        return cleaned;
    }

    public static TripSummaryMetrics AnalyzeTrack(
        IReadOnlyList<TripPoint> rawPoints,
        double stopThresholdMinutes = 15,
        double idleSpeedKmh = 2.0)
    {
        var points = CleanPoints(rawPoints);
        var metrics = new TripSummaryMetrics();
        if (points.Count < 2)
        {
            metrics.SpeedBands = CreateEmptyBands();
            return metrics;
        }

        var bandLabels = new (string Label, double Min, double? Max)[]
        {
            ("Idle", 0, idleSpeedKmh),
            ("0–30 km/h", idleSpeedKmh, 30),
            ("30–60 km/h", 30, 60),
            ("60–90 km/h", 60, 90),
            ("90+ km/h", 90, null)
        };
        var bandSec = new double[bandLabels.Length];
        var bandDistKm = new double[bandLabels.Length];
        var cruiseBuckets = new Dictionary<int, double>(); // 5 km/h bucket -> seconds

        double totalDistM = 0;
        double measuredDistM = 0;
        double movingSec = 0;
        double idleSec = 0;
        double parkedOffSec = 0;
        double maxSpeed = 0;
        double elevGain = 0;
        double elevLoss = 0;
        double? lastElev = points[0].AltitudeM;

        // Track stops inside ~75m radius.
        int stopAnchorIdx = 0;
        DateTime stopStartUtc = points[0].TimestampUtc;
        bool inStationary = false;
        double prevSpeedKmh = Math.Clamp(points[0].SpeedKmh, 0, 200);
        double rawPrev2 = prevSpeedKmh;
        double rawPrev1 = prevSpeedKmh;
        DateTime lastBrakeUtc = DateTime.MinValue;
        DateTime lastAccelUtc = DateTime.MinValue;

        for (int i = 1; i < points.Count; i++)
        {
            var prev = points[i - 1];
            var cur = points[i];
            var dt = (cur.TimestampUtc - prev.TimestampUtc).TotalSeconds;
            if (dt <= 0) continue;

            var segDistM = HaversineMeters(prev.Lat, prev.Lon, cur.Lat, cur.Lon);

            // Detect parked / engine-off gap stops between clubbed legs (do NOT count as idling or speed jump).
            if (dt >= 120)
            {
                if (segDistM <= 500)
                {
                    if (inStationary)
                        inStationary = false;

                    parkedOffSec += dt;
                    var gapMin = dt / 60.0;
                    if (gapMin >= Math.Min(2.0, stopThresholdMinutes))
                    {
                        metrics.Stops.Add(new TripStop
                        {
                            Lat = prev.Lat,
                            Lon = prev.Lon,
                            ArrivedAtUtc = prev.TimestampUtc,
                            DepartedAtUtc = cur.TimestampUtc,
                            DurationMinutes = Math.Round(gapMin, 1),
                            Label = $"Engine off · Parked ({Math.Round(gapMin):0} min)",
                            IsGapStop = true
                        });
                    }
                }
                else
                {
                    totalDistM += segDistM;
                    parkedOffSec += dt;
                }
                stopAnchorIdx = i;
                prevSpeedKmh = Math.Clamp(cur.SpeedKmh, 0, 200);
                rawPrev2 = prevSpeedKmh;
                rawPrev1 = prevSpeedKmh;
                lastElev = cur.AltitudeM ?? lastElev;
                continue;
            }

            // Prefer hardware Doppler speed when present; only fall back to distance/time for clean fixes.
            var acc = cur.AccuracyM ?? 10.0;
            double gpsSpd;
            if (cur.SpeedKmh > 0.1)
            {
                gpsSpd = cur.SpeedKmh;
            }
            else if (dt >= 1.0 && segDistM >= Math.Max(8.0, acc * 1.1))
            {
                gpsSpd = (segDistM / dt) * 3.6;
            }
            else
            {
                gpsSpd = 0;
            }

            // Clamp stationary drift smaller than GPS accuracy noise.
            var minNoiseM = Math.Max(3.5, acc * 0.5);
            if (gpsSpd < idleSpeedKmh && segDistM < minNoiseM)
            {
                segDistM = 0;
                gpsSpd = 0;
            }
            if (gpsSpd > 200) gpsSpd = prevSpeedKmh;

            // Enforce physical acceleration limits (+0.65g accel, -1.1g braking) to kill single-fix spikes.
            if (dt is >= 0.5 and <= 15.0)
            {
                var maxUpKmh = 6.4 * 3.6 * dt;   // ~23 km/h per second
                var maxDownKmh = 10.8 * 3.6 * dt; // ~39 km/h per second
                if (gpsSpd > prevSpeedKmh + maxUpKmh)
                    gpsSpd = prevSpeedKmh + maxUpKmh;
                else if (gpsSpd < prevSpeedKmh - maxDownKmh)
                    gpsSpd = prevSpeedKmh - maxDownKmh;
            }

            // 3-sample median filter rejects isolated spike points before top-speed tracking.
            var medianSpd = Median3(rawPrev2, rawPrev1, gpsSpd);
            rawPrev2 = rawPrev1;
            rawPrev1 = gpsSpd;

            var smoothedSpeed = gpsSpd < idleSpeedKmh ? gpsSpd : (prevSpeedKmh * 0.35 + medianSpd * 0.65);

            // Use exact dt (already < 120s) so a 61–119s gap never inflates implied speed.
            var clampedDt = dt;
            var segMeasuredM = segDistM;
            // When hardware Doppler speed is present, clamp GPS multipath zig-zag so distance
            // stays consistent with real speed on short drives.
            if (cur.SpeedKmh > 0.1 || prev.SpeedKmh > 0.1)
            {
                var maxPhysicalM = (Math.Max(cur.SpeedKmh, prev.SpeedKmh) / 3.6) * dt * 1.15 + 6.0;
                if (segMeasuredM > maxPhysicalM)
                    segMeasuredM = maxPhysicalM;
            }
            var segKm = segMeasuredM / 1000.0;
            totalDistM += segDistM;
            measuredDistM += segMeasuredM;

            if (smoothedSpeed >= idleSpeedKmh)
            {
                movingSec += clampedDt;
                var bucket = (int)(Math.Round(smoothedSpeed / 5.0) * 5);
                if (bucket >= 5)
                    cruiseBuckets[bucket] = cruiseBuckets.GetValueOrDefault(bucket) + clampedDt;
            }
            else
            {
                idleSec += clampedDt;
            }

            // Use median-filtered speed so one bad fix cannot inflate Top Speed.
            if (medianSpd > maxSpeed) maxSpeed = medianSpd;

            int bandIdx = smoothedSpeed < idleSpeedKmh ? 0
                : smoothedSpeed < 30 ? 1
                : smoothedSpeed < 60 ? 2
                : smoothedSpeed < 90 ? 3 : 4;
            bandSec[bandIdx] += clampedDt;
            bandDistKm[bandIdx] += segKm;

            // Elevation gain/loss with 3m hysteresis to suppress barometer/GPS noise.
            if (cur.AltitudeM.HasValue)
            {
                if (lastElev.HasValue)
                {
                    var dElev = cur.AltitudeM.Value - lastElev.Value;
                    if (Math.Abs(dElev) >= 3.0)
                    {
                        if (dElev > 0) elevGain += dElev;
                        else elevLoss += -dElev;
                        lastElev = cur.AltitudeM.Value;
                    }
                }
                else lastElev = cur.AltitudeM.Value;
            }

            // Harsh braking / acceleration detection from delta-v / delta-t.
            if (dt is >= 0.5 and <= 6.0 && (prevSpeedKmh >= 8 || smoothedSpeed >= 8))
            {
                var accelMps2 = ((smoothedSpeed - prevSpeedKmh) / 3.6) / dt;
                var accelG = accelMps2 / GravityMps2;
                if (accelG <= -0.35 && (cur.TimestampUtc - lastBrakeUtc).TotalSeconds >= 4)
                {
                    metrics.Events.Add(new TripEvent
                    {
                        TimestampUtc = cur.TimestampUtc,
                        Lat = cur.Lat,
                        Lon = cur.Lon,
                        Kind = TripEventKind.HardBrake,
                        MagnitudeG = Math.Round(Math.Abs(accelG), 2),
                        SpeedKmh = Math.Round(smoothedSpeed, 1),
                        PointIndex = i
                    });
                    lastBrakeUtc = cur.TimestampUtc;
                }
                else if (accelG >= 0.30 && (cur.TimestampUtc - lastAccelUtc).TotalSeconds >= 4)
                {
                    metrics.Events.Add(new TripEvent
                    {
                        TimestampUtc = cur.TimestampUtc,
                        Lat = cur.Lat,
                        Lon = cur.Lon,
                        Kind = TripEventKind.HardAccel,
                        MagnitudeG = Math.Round(accelG, 2),
                        SpeedKmh = Math.Round(smoothedSpeed, 1),
                        PointIndex = i
                    });
                    lastAccelUtc = cur.TimestampUtc;
                }
            }

            // Stop clustering
            var anchor = points[stopAnchorIdx];
            var distFromAnchor = HaversineMeters(anchor.Lat, anchor.Lon, cur.Lat, cur.Lon);
            if (smoothedSpeed < idleSpeedKmh && distFromAnchor <= 75)
            {
                if (!inStationary)
                {
                    inStationary = true;
                    stopStartUtc = prev.TimestampUtc;
                }
            }
            else
            {
                if (inStationary)
                {
                    var durMin = (prev.TimestampUtc - stopStartUtc).TotalMinutes;
                    if (durMin >= stopThresholdMinutes)
                    {
                        metrics.Stops.Add(new TripStop
                        {
                            Lat = anchor.Lat,
                            Lon = anchor.Lon,
                            ArrivedAtUtc = stopStartUtc,
                            DepartedAtUtc = prev.TimestampUtc,
                            DurationMinutes = Math.Round(durMin, 1),
                            Label = $"Idle stop ({Math.Round(durMin):0} min)"
                        });
                    }
                    inStationary = false;
                }
                stopAnchorIdx = i;
            }

            prevSpeedKmh = smoothedSpeed;
        }

        if (inStationary)
        {
            var last = points[^1];
            var durMin = (last.TimestampUtc - stopStartUtc).TotalMinutes;
            if (durMin >= stopThresholdMinutes)
            {
                var anchor = points[stopAnchorIdx];
                metrics.Stops.Add(new TripStop
                {
                    Lat = anchor.Lat,
                    Lon = anchor.Lon,
                    ArrivedAtUtc = stopStartUtc,
                    DepartedAtUtc = last.TimestampUtc,
                    DurationMinutes = Math.Round(durMin, 1),
                    Label = $"Idle stop ({Math.Round(durMin):0} min)"
                });
            }
        }

        var totalSec = Math.Max(0, (points[^1].TimestampUtc - points[0].TimestampUtc).TotalSeconds);
        var driveSec = movingSec + idleSec;
        var distKm = totalDistM / 1000.0;
        var measuredKm = measuredDistM / 1000.0;
        var cruising = cruiseBuckets.Count > 0
            ? cruiseBuckets.OrderByDescending(kv => kv.Value).First().Key
            : (movingSec > 0 ? measuredKm / (movingSec / 3600.0) : 0);

        metrics.DistanceKm = Math.Round(distKm, 2);
        metrics.TotalSeconds = Math.Round(totalSec, 1);
        metrics.MovingSeconds = Math.Round(movingSec, 1);
        metrics.IdleSeconds = Math.Round(idleSec, 1);
        metrics.ParkedOffSeconds = Math.Round(parkedOffSec, 1);
        // Avg speed uses measured Engine-ON segments (never dropout gaps or zig-zag noise),
        // and can never physically exceed top speed.
        var avgSpd = driveSec > 0 ? Math.Round(measuredKm / (driveSec / 3600.0), 1) : 0;
        var movAvgSpd = movingSec > 0 ? Math.Round(measuredKm / (movingSec / 3600.0), 1) : 0;
        var roundedMax = Math.Round(maxSpeed, 1);
        if (roundedMax > 0)
        {
            avgSpd = Math.Min(avgSpd, roundedMax);
            movAvgSpd = Math.Min(movAvgSpd, roundedMax);
        }
        metrics.AvgSpeedKmh = avgSpd;
        metrics.MovingAvgSpeedKmh = movAvgSpd;
        metrics.CruisingSpeedKmh = Math.Round(cruising, 0);
        metrics.MaxSpeedKmh = roundedMax;
        metrics.ElevationGainM = Math.Round(elevGain, 0);
        metrics.ElevationLossM = Math.Round(elevLoss, 0);

        // Fluidity ignores parked gap stops between legs (only counts in-drive moving vs idling).
        var movingRatio = (movingSec + idleSec) > 0 ? movingSec / (movingSec + idleSec) : 0;
        var eventPenalty = distKm > 0.5
            ? Math.Min(35, (metrics.Events.Count / Math.Max(1.0, distKm)) * 18.0)
            : 0;
        metrics.FluidityScore = (int)Math.Clamp(Math.Round(movingRatio * 100.0 - eventPenalty), 0, 100);

        var totalBandSec = bandSec.Sum();
        metrics.SpeedBands = bandLabels.Select((b, idx) => new TripSpeedBand
        {
            Label = b.Label,
            MinKmh = b.Min,
            MaxKmh = b.Max,
            Seconds = Math.Round(bandSec[idx], 1),
            DistanceKm = Math.Round(bandDistKm[idx], 2),
            SharePct = totalBandSec > 0 ? Math.Round((bandSec[idx] / totalBandSec) * 100.0, 1) : 0
        }).ToList();

        return metrics;
    }

    private static double Median3(double a, double b, double c)
    {
        if (a > b) (a, b) = (b, a);
        if (b > c) (b, c) = (c, b);
        if (a > b) (a, b) = (b, a);
        return b;
    }

    public static bool CanClubTrips(
        TripEntry earlier,
        TripEntry later,
        double maxLegKm = 20,
        int maxGapMinutes = 120,
        int maxSpanMinutes = 240,
        double maxAnchorDistanceM = 500)
    {
        if (!earlier.RecordedViaGps || !later.RecordedViaGps) return false;
        if (!string.Equals(earlier.VehicleId, later.VehicleId, StringComparison.OrdinalIgnoreCase)) return false;
        if (earlier.IsPassenger != later.IsPassenger) return false;

        var earlierEnd = earlier.EndedAtUtc ?? earlier.StartedAtUtc;
        var laterEnd = later.EndedAtUtc ?? later.StartedAtUtc;
        var gapMin = (later.StartedAtUtc - earlierEnd).TotalMinutes;
        if (gapMin < -2 || gapMin > maxGapMinutes) return false;

        var spanMin = (laterEnd - earlier.StartedAtUtc).TotalMinutes;
        if (spanMin > maxSpanMinutes) return false;

        var earlierLastLeg = earlier.LastLegDistanceKm > 0 ? earlier.LastLegDistanceKm : earlier.DistanceKm;
        if (earlierLastLeg > maxLegKm || later.DistanceKm > maxLegKm) return false;

        if (earlier.EndLat.HasValue && earlier.EndLon.HasValue && later.StartLat.HasValue && later.StartLon.HasValue)
        {
            if (HaversineMeters(earlier.EndLat.Value, earlier.EndLon.Value, later.StartLat.Value, later.StartLon.Value) > maxAnchorDistanceM)
                return false;
        }

        return true;
    }

    public static (TripEntry Merged, List<TripPoint> Points) MergeTwoTrips(
        TripEntry earlier,
        IReadOnlyList<TripPoint> earlierPts,
        TripEntry later,
        IReadOnlyList<TripPoint> laterPts)
    {
        var combined = CleanPoints([.. earlierPts, .. laterPts]);
        var metrics = AnalyzeTrack(combined, stopThresholdMinutes: 2);
        var legs = Math.Max(1, earlier.LegCount) + Math.Max(1, later.LegCount);
        var stopCount = Math.Max(metrics.Stops.Count, legs - 1);

        // Compute exact engine-off gap directly from previous trip end time -> new trip start time.
        var earlierEndUtc = earlier.EndedAtUtc ?? (earlierPts.Count > 0 ? earlierPts[^1].TimestampUtc : earlier.StartedAtUtc);
        var laterStartUtc = later.StartedAtUtc;
        var legGapSec = Math.Max(0, (laterStartUtc - earlierEndUtc).TotalSeconds);
        var parkedOffSec = Math.Round(Math.Max(metrics.ParkedOffSeconds, earlier.ParkedOffSeconds + later.ParkedOffSeconds + legGapSec), 1);

        // If the gap was under 120s (brief ignition off), don't leave it mistakenly counted inside IdleSeconds.
        var idleSec = metrics.IdleSeconds;
        if (legGapSec > 0 && legGapSec < 120 && metrics.ParkedOffSeconds < parkedOffSec)
            idleSec = Math.Max(0, Math.Round(earlier.IdleSeconds + later.IdleSeconds, 1));
        var driveSec = metrics.MovingSeconds + idleSec;
        var distKm = metrics.DistanceKm > 0 ? metrics.DistanceKm : Math.Round(earlier.DistanceKm + later.DistanceKm, 2);
        var avgSpeed = metrics.AvgSpeedKmh;
        if (metrics.MaxSpeedKmh > 0) avgSpeed = Math.Min(avgSpeed, metrics.MaxSpeedKmh);

        var mergedNotes = string.Join("\n", new[] { earlier.Notes, later.Notes }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase));

        double? fuelCost = null;
        if (earlier.EstimatedFuelCost.HasValue || later.EstimatedFuelCost.HasValue)
            fuelCost = Math.Round((earlier.EstimatedFuelCost ?? 0) + (later.EstimatedFuelCost ?? 0), 0);

        var merged = new TripEntry
        {
            Id = earlier.Id,
            VehicleId = earlier.VehicleId,
            Category = earlier.Category,
            Tags = earlier.Tags,
            IsPassenger = earlier.IsPassenger,
            StartPlace = earlier.StartPlace,
            EndPlace = later.EndPlace,
            StartedAtUtc = combined.Count > 0 ? combined[0].TimestampUtc : earlier.StartedAtUtc,
            EndedAtUtc = combined.Count > 0 ? combined[^1].TimestampUtc : (later.EndedAtUtc ?? later.StartedAtUtc),
            StartOdometerKm = earlier.StartOdometerKm,
            EndOdometerKm = later.EndOdometerKm ?? earlier.EndOdometerKm,
            DistanceKm = distKm,
            EstimatedFuelCost = fuelCost,
            TotalSeconds = metrics.TotalSeconds > 0 ? metrics.TotalSeconds : Math.Round(driveSec + parkedOffSec, 1),
            MovingSeconds = metrics.MovingSeconds,
            IdleSeconds = idleSec,
            ParkedOffSeconds = parkedOffSec,
            AvgSpeedKmh = avgSpeed,
            CruisingSpeedKmh = metrics.CruisingSpeedKmh,
            MaxSpeedKmh = metrics.MaxSpeedKmh,
            ElevationGainM = metrics.ElevationGainM,
            ElevationLossM = metrics.ElevationLossM,
            HardBrakes = metrics.Events.Count(e => e.Kind == TripEventKind.HardBrake),
            HardAccels = metrics.Events.Count(e => e.Kind == TripEventKind.HardAccel),
            StopCount = stopCount,
            LegCount = legs,
            LastLegDistanceKm = later.LastLegDistanceKm > 0 ? later.LastLegDistanceKm : later.DistanceKm,
            FluidityScore = metrics.FluidityScore,
            StartLat = earlier.StartLat ?? (combined.Count > 0 ? combined[0].Lat : null),
            StartLon = earlier.StartLon ?? (combined.Count > 0 ? combined[0].Lon : null),
            EndLat = later.EndLat ?? (combined.Count > 0 ? combined[^1].Lat : null),
            EndLon = later.EndLon ?? (combined.Count > 0 ? combined[^1].Lon : null),
            RecordedViaGps = true,
            Source = earlier.Source,
            Notes = mergedNotes,
            CreatedAtUtc = earlier.CreatedAtUtc
        };

        return (merged, combined);
    }

    public static (List<TripPoint> FirstPart, List<TripPoint> SecondPart) SplitTrackAtStop(
        IReadOnlyList<TripPoint> points,
        TripStop stop)
    {
        var first = points.Where(p => p.TimestampUtc <= stop.ArrivedAtUtc).ToList();
        var second = points.Where(p => p.TimestampUtc >= stop.DepartedAtUtc).ToList();
        if (first.Count == 0 || second.Count == 0)
        {
            var mid = stop.ArrivedAtUtc + TimeSpan.FromTicks((stop.DepartedAtUtc - stop.ArrivedAtUtc).Ticks / 2);
            first = points.Where(p => p.TimestampUtc <= mid).ToList();
            second = points.Where(p => p.TimestampUtc > mid).ToList();
        }
        return (first, second);
    }

    public static void ApplyMetricsToTrip(TripEntry trip, TripSummaryMetrics metrics)
    {
        if (metrics.DistanceKm > 0) trip.DistanceKm = metrics.DistanceKm;
        trip.TotalSeconds = metrics.TotalSeconds;
        trip.MovingSeconds = metrics.MovingSeconds;
        trip.IdleSeconds = metrics.IdleSeconds;
        trip.ParkedOffSeconds = metrics.ParkedOffSeconds;
        trip.AvgSpeedKmh = metrics.AvgSpeedKmh;
        trip.CruisingSpeedKmh = metrics.CruisingSpeedKmh;
        trip.MaxSpeedKmh = metrics.MaxSpeedKmh;
        trip.ElevationGainM = metrics.ElevationGainM;
        trip.ElevationLossM = metrics.ElevationLossM;
        trip.HardBrakes = metrics.Events.Count(e => e.Kind == TripEventKind.HardBrake);
        trip.HardAccels = metrics.Events.Count(e => e.Kind == TripEventKind.HardAccel);
        trip.StopCount = metrics.Stops.Count;
        trip.FluidityScore = metrics.FluidityScore;
    }

    public static (List<(TripEntry Trip, List<TripPoint> Points)> Kept, List<string> DeletedIds, int MergeCount, int RecalcCount) ClubTripSequence(
        IEnumerable<(TripEntry Trip, List<TripPoint> Points)> input,
        double maxLegKm = 20,
        int maxGapMinutes = 120,
        int maxSpanMinutes = 240)
    {
        var sorted = input
            .OrderBy(x => x.Trip.VehicleId)
            .ThenBy(x => x.Trip.StartedAtUtc)
            .ToList();

        var kept = new List<(TripEntry Trip, List<TripPoint> Points)>();
        var deletedIds = new List<string>();
        int merges = 0;
        int recalcs = 0;

        foreach (var item in sorted)
        {
            var curTrip = item.Trip;
            var curPts = item.Points;

            // Recalculate single GPS trips with the spike-proof filter before checking clubbing.
            if (curTrip.RecordedViaGps && curPts.Count >= 2)
            {
                var cleaned = CleanPoints(curPts);
                var m = AnalyzeTrack(cleaned, stopThresholdMinutes: 2);
                if (Math.Abs(m.MaxSpeedKmh - curTrip.MaxSpeedKmh) > 0.5 ||
                    Math.Abs(m.DistanceKm - curTrip.DistanceKm) > 0.05 ||
                    Math.Abs(m.ParkedOffSeconds - curTrip.ParkedOffSeconds) > 1.0 ||
                    Math.Abs(m.IdleSeconds - curTrip.IdleSeconds) > 1.0 ||
                    Math.Abs(m.AvgSpeedKmh - curTrip.AvgSpeedKmh) > 0.5 ||
                    m.FluidityScore != curTrip.FluidityScore)
                    recalcs++;
                ApplyMetricsToTrip(curTrip, m);
                curPts = cleaned;
            }

            if (kept.Count > 0 && CanClubTrips(kept[^1].Trip, curTrip, maxLegKm, maxGapMinutes, maxSpanMinutes))
            {
                var (merged, mergedPts) = MergeTwoTrips(kept[^1].Trip, kept[^1].Points, curTrip, curPts);
                kept[^1] = (merged, mergedPts);
                deletedIds.Add(curTrip.Id);
                merges++;
            }
            else
            {
                kept.Add((curTrip, curPts));
            }
        }

        return (kept, deletedIds, merges, recalcs);
    }

    private static List<TripSpeedBand> CreateEmptyBands() =>
    [
        new() { Label = "Idle", MinKmh = 0, MaxKmh = 2 },
        new() { Label = "0–30 km/h", MinKmh = 2, MaxKmh = 30 },
        new() { Label = "30–60 km/h", MinKmh = 30, MaxKmh = 60 },
        new() { Label = "60–90 km/h", MinKmh = 60, MaxKmh = 90 },
        new() { Label = "90+ km/h", MinKmh = 90, MaxKmh = null }
    ];

    public static bool IsInsidePrivacyZone(double lat, double lon, IReadOnlyList<PrivacyZone>? zones)
    {
        if (zones == null || zones.Count == 0) return false;
        foreach (var z in zones)
        {
            if (z.RadiusMeters <= 0) continue;
            if (HaversineMeters(lat, lon, z.Lat, z.Lon) <= z.RadiusMeters)
                return true;
        }
        return false;
    }

    public static List<TripPoint> FilterPointsOutsidePrivacyZones(IReadOnlyList<TripPoint> points, IReadOnlyList<PrivacyZone>? zones)
    {
        if (zones == null || zones.Count == 0) return [.. points];
        return points.Where(p => !IsInsidePrivacyZone(p.Lat, p.Lon, zones)).ToList();
    }

    public static List<TripEntry> SearchTrips(IEnumerable<TripEntry> trips, string? query, DateTime? nowLocal = null)
    {
        var list = trips.ToList();
        var q = (query ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(q)) return list;

        var refNow = nowLocal ?? DateTime.Now;
        var qLower = q.ToLowerInvariant();

        double? minKm = null;
        double? maxKm = null;
        var overMatch = OverDistRegex.Match(qLower);
        if (overMatch.Success && double.TryParse(overMatch.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ov))
        {
            minKm = ov;
            qLower = qLower.Replace(overMatch.Value, " ");
        }
        var underMatch = UnderDistRegex.Match(qLower);
        if (underMatch.Success && double.TryParse(underMatch.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var uv))
        {
            maxKm = uv;
            qLower = qLower.Replace(underMatch.Value, " ");
        }

        DateTime? dateStart = null;
        DateTime? dateEnd = null;
        if (qLower.Contains("today"))
        {
            dateStart = refNow.Date;
            dateEnd = refNow.Date.AddDays(1);
            qLower = qLower.Replace("today", " ");
        }
        else if (qLower.Contains("yesterday"))
        {
            dateStart = refNow.Date.AddDays(-1);
            dateEnd = refNow.Date;
            qLower = qLower.Replace("yesterday", " ");
        }
        else if (qLower.Contains("last week"))
        {
            dateStart = refNow.Date.AddDays(-14);
            dateEnd = refNow.Date.AddDays(1);
            qLower = qLower.Replace("last week", " ");
        }
        else if (qLower.Contains("this week"))
        {
            dateStart = refNow.Date.AddDays(-7);
            dateEnd = refNow.Date.AddDays(1);
            qLower = qLower.Replace("this week", " ");
        }
        else if (qLower.Contains("this month"))
        {
            dateStart = new DateTime(refNow.Year, refNow.Month, 1);
            dateEnd = dateStart.Value.AddMonths(1);
            qLower = qLower.Replace("this month", " ");
        }
        else
        {
            var dm = DayMonthRegex.Match(qLower);
            if (dm.Success &&
                int.TryParse(dm.Groups[1].Value, out var day) &&
                DateTime.TryParseExact(dm.Groups[2].Value[..3], "MMM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var mDt))
            {
                var year = refNow.Year;
                var candidate = new DateTime(year, mDt.Month, Math.Clamp(day, 1, DateTime.DaysInMonth(year, mDt.Month)));
                if (candidate > refNow.Date.AddDays(1))
                    candidate = candidate.AddYears(-1);
                dateStart = candidate;
                dateEnd = candidate.AddDays(1);
                qLower = qLower.Replace(dm.Value, " ");
            }
        }

        var tokens = qLower.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .ToList();

        var scored = new List<(TripEntry Trip, int Score)>();
        foreach (var t in list)
        {
            if (minKm.HasValue && t.DistanceKm < minKm.Value) continue;
            if (maxKm.HasValue && t.DistanceKm > maxKm.Value) continue;

            var localDate = t.StartedAtUtc.ToLocalTime().Date;
            if (dateStart.HasValue && localDate < dateStart.Value) continue;
            if (dateEnd.HasValue && localDate >= dateEnd.Value) continue;

            if (tokens.Count == 0)
            {
                scored.Add((t, 1));
                continue;
            }

            var haystack = $"{t.Title} {t.Category} {t.Tags} {t.StartPlace} {t.EndPlace} {t.Notes}".ToLowerInvariant();
            var hayWords = haystack.Split([' ', ',', ';', '-', '·', '/', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
            int score = 0;
            bool allMatch = true;
            foreach (var tok in tokens)
            {
                if (haystack.Contains(tok, StringComparison.Ordinal))
                {
                    score += 3;
                }
                else if (tok.Length >= 4 && hayWords.Any(w => EditDistanceAtMostOne(w, tok)))
                {
                    score += 1;
                }
                else
                {
                    allMatch = false;
                    break;
                }
            }
            if (allMatch) scored.Add((t, score));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Trip.StartedAtUtc)
            .Select(x => x.Trip)
            .ToList();
    }

    private static bool EditDistanceAtMostOne(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        int i = 0, j = 0, edits = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++edits > 1) return false;
            if (a.Length > b.Length) i++;
            else if (b.Length > a.Length) j++;
            else { i++; j++; }
        }
        if (i < a.Length || j < b.Length) edits++;
        return edits <= 1;
    }

    public static TripPeriodInsights ComputePeriodInsights(
        IEnumerable<TripEntry> allTrips,
        DateTime startUtc,
        DateTime endUtc,
        bool includePassenger = false)
    {
        var trips = allTrips
            .Where(t => t.StartedAtUtc >= startUtc && t.StartedAtUtc < endUtc && (includePassenger || !t.IsPassenger))
            .OrderByDescending(t => t.StartedAtUtc)
            .ToList();

        var insights = new TripPeriodInsights { TripCount = trips.Count };
        if (trips.Count == 0)
        {
            insights.SpeedBands = CreateEmptyBands();
            return insights;
        }

        insights.TotalDistanceKm = Math.Round(trips.Sum(t => t.DistanceKm), 1);
        insights.TotalMovingSeconds = Math.Round(trips.Sum(t => t.MovingSeconds > 0 ? t.MovingSeconds : Math.Max(0, t.TotalSeconds - t.ParkedOffSeconds)), 1);
        insights.TotalIdleSeconds = Math.Round(trips.Sum(t => t.IdleSeconds), 1);
        insights.TotalParkedOffSeconds = Math.Round(trips.Sum(t => t.ParkedOffSeconds), 1);
        insights.AvgTripDistanceKm = Math.Round(insights.TotalDistanceKm / trips.Count, 1);
        insights.WeightedAvgSpeedKmh = insights.TotalMovingSeconds > 0
            ? Math.Round(insights.TotalDistanceKm / (insights.TotalMovingSeconds / 3600.0), 1)
            : 0;
        insights.TopSpeedKmh = Math.Round(trips.Max(t => t.MaxSpeedKmh), 1);
        var cruiseTrips = trips.Where(t => t.CruisingSpeedKmh > 0).ToList();
        insights.AvgCruisingSpeedKmh = cruiseTrips.Count > 0
            ? Math.Round(cruiseTrips.Average(t => t.CruisingSpeedKmh), 0)
            : 0;
        insights.TotalHardBrakes = trips.Sum(t => t.HardBrakes);
        insights.TotalHardAccels = trips.Sum(t => t.HardAccels);
        var fluidTrips = trips.Where(t => t.FluidityScore > 0).ToList();
        insights.AvgFluidityScore = fluidTrips.Count > 0
            ? Math.Round(fluidTrips.Average(t => t.FluidityScore), 0)
            : 0;

        insights.LongestTrip = trips.OrderByDescending(t => t.DistanceKm).FirstOrDefault();
        insights.FastestCruiseTrip = cruiseTrips.OrderByDescending(t => t.CruisingSpeedKmh).FirstOrDefault();

        var byDay = trips
            .GroupBy(t => t.StartedAtUtc.ToLocalTime().Date)
            .Select(g => new TripCalendarDay
            {
                DateLocal = g.Key,
                TripCount = g.Count(),
                DistanceKm = Math.Round(g.Sum(x => x.DistanceKm), 1)
            })
            .OrderBy(d => d.DateLocal)
            .ToList();
        insights.CalendarDays = byDay;
        var busiest = byDay.OrderByDescending(d => d.DistanceKm).FirstOrDefault();
        if (busiest != null)
        {
            insights.BusiestDay = busiest.DateLocal;
            insights.BusiestDayKm = busiest.DistanceKm;
        }

        foreach (var t in trips)
        {
            var hr = t.StartedAtUtc.ToLocalTime().Hour;
            if (hr is >= 0 and < 24) insights.HourlyCounts[hr]++;
        }

        // Approximate speed bands from per-trip idle + cruising/avg speed when full tracks aren't loaded.
        var bandSec = new double[5];
        foreach (var t in trips)
        {
            bandSec[0] += t.IdleSeconds;
            var mov = t.MovingSeconds > 0 ? t.MovingSeconds : t.TotalSeconds;
            var spd = t.CruisingSpeedKmh > 0 ? t.CruisingSpeedKmh : t.AvgSpeedKmh;
            if (mov <= 0) continue;
            var idx = spd < 30 ? 1 : spd < 60 ? 2 : spd < 90 ? 3 : 4;
            bandSec[idx] += mov;
        }
        var totalBand = bandSec.Sum();
        var templates = CreateEmptyBands();
        for (int i = 0; i < templates.Count; i++)
        {
            templates[i].Seconds = Math.Round(bandSec[i], 1);
            templates[i].SharePct = totalBand > 0 ? Math.Round((bandSec[i] / totalBand) * 100.0, 1) : 0;
        }
        insights.SpeedBands = templates;

        return insights;
    }

    public static string FormatDuration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        if (ts.TotalMinutes >= 1) return $"{ts.Minutes}m {ts.Seconds}s";
        return $"{ts.Seconds}s";
    }

    public static string FormatTimeAgo(DateTime utc, DateTime? nowUtc = null)
    {
        var diff = (nowUtc ?? DateTime.UtcNow) - utc;
        if (diff.TotalMinutes < 1) return "just now";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes}m ago";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours}h {diff.Minutes}m ago";
        return $"{(int)diff.TotalDays}d ago";
    }

    public static string BuildGoogleMapsUrl(double lat, double lon, string? label = null)
    {
        var coords = $"{lat.ToString("0.######", CultureInfo.InvariantCulture)},{lon.ToString("0.######", CultureInfo.InvariantCulture)}";
        if (string.IsNullOrWhiteSpace(label))
            return $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(coords)}";
        return $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(coords)}";
    }

    public static string SpeedColorHex(double speedKmh)
    {
        if (speedKmh < 20) return "#38BDF8";
        if (speedKmh < 45) return "#22C55E";
        if (speedKmh < 75) return "#EAB308";
        if (speedKmh < 100) return "#F97316";
        return "#EF4444";
    }

    public static string BuildTripMapHtml(
        IReadOnlyList<TripPoint> points,
        IReadOnlyList<TripStop>? stops,
        IReadOnlyList<TripEvent>? events,
        bool isDark)
    {
        var bg = isDark ? "#0C1422" : "#F1F5F9";
        var fg = isDark ? "#E2E8F0" : "#0F172A";
        var tileFilterCss = isDark ? DarkTileFilterCss : string.Empty;

        var ptsJson = JsonSerializer.Serialize(points.Select((p, i) => new
        {
            lat = Math.Round(p.Lat, 6),
            lon = Math.Round(p.Lon, 6),
            spd = Math.Round(p.SpeedKmh, 1),
            c = SpeedColorHex(p.SpeedKmh),
            i
        }));
        var stopsJson = JsonSerializer.Serialize((stops ?? []).Select(s => new
        {
            lat = Math.Round(s.Lat, 6),
            lon = Math.Round(s.Lon, 6),
            label = s.Label,
            gap = s.IsGapStop
        }));
        var evJson = JsonSerializer.Serialize((events ?? []).Select(e => new
        {
            lat = Math.Round(e.Lat, 6),
            lon = Math.Round(e.Lon, 6),
            kind = e.Kind == TripEventKind.HardBrake ? "B" : "A",
            label = e.Kind == TripEventKind.HardBrake ? $"Hard brake ({e.MagnitudeG:0.##}g)" : $"Hard accel ({e.MagnitudeG:0.##}g)",
            i = e.PointIndex
        }));

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
            <meta name="viewport" content="width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no" />
            <link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css" />
            <script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script>
            <style>
              html, body, #map { margin:0; padding:0; width:100%; height:100%; background:{{bg}}; color:{{fg}}; font-family:sans-serif; overflow:hidden; }
              {{tileFilterCss}}
              #fallback { display:none; width:100%; height:100%; align-items:center; justify-content:center; flex-direction:column; }
              .legend { position:absolute; bottom:8px; left:8px; z-index:999; background:rgba(12,20,34,0.82); color:#E2E8F0; font-size:10px; padding:4px 8px; border-radius:8px; display:flex; gap:6px; align-items:center; }
              .dot { width:8px; height:8px; border-radius:50%; display:inline-block; }
            </style>
            </head>
            <body>
            <div id="map"></div>
            <div id="fallback"><svg id="fbSvg" viewBox="0 0 320 200" style="width:94%;height:86%"></svg><div style="font-size:11px;opacity:.75">Offline route preview</div></div>
            <div class="legend">
              <span><i class="dot" style="background:#38BDF8"></i>&lt;20</span>
              <span><i class="dot" style="background:#22C55E"></i>20-45</span>
              <span><i class="dot" style="background:#EAB308"></i>45-75</span>
              <span><i class="dot" style="background:#F97316"></i>75-100</span>
              <span><i class="dot" style="background:#EF4444"></i>100+</span>
            </div>
            <script>
            const pts = {{ptsJson}};
            const stops = {{stopsJson}};
            const evs = {{evJson}};
            let map, highlightMarker;
            function sendIdx(i) { window.location.href = 'carpulse://point?idx=' + i; }
            window.highlightPoint = function(idx) {
              if (!map || !pts.length) return;
              const p = pts[Math.max(0, Math.min(pts.length - 1, idx))];
              if (!highlightMarker) {
                highlightMarker = L.circleMarker([p.lat, p.lon], { radius:8, color:'#ffffff', weight:2.5, fillColor:'#00D4B6', fillOpacity:1 }).addTo(map);
              } else {
                highlightMarker.setLatLng([p.lat, p.lon]);
              }
            };
            if (typeof L === 'undefined') {
              document.getElementById('map').style.display = 'none';
              document.getElementById('fallback').style.display = 'flex';
              if (pts.length > 1) {
                const lats = pts.map(p=>p.lat), lons = pts.map(p=>p.lon);
                const minLat = Math.min(...lats), maxLat = Math.max(...lats), minLon = Math.min(...lons), maxLon = Math.max(...lons);
                const rLat = Math.max(0.0005, maxLat - minLat), rLon = Math.max(0.0005, maxLon - minLon);
                const d = pts.map((p,i)=> (i?'L':'M') + (12 + ((p.lon-minLon)/rLon)*296).toFixed(1) + ' ' + (188 - ((p.lat-minLat)/rLat)*176).toFixed(1)).join(' ');
                document.getElementById('fbSvg').innerHTML = '<path d="' + d + '" fill="none" stroke="#00D4B6" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/>';
              }
            } else {
              map = L.map('map', { zoomControl: true, attributionControl: true });
              L.tileLayer('{{FreeMapTileUrl}}', { maxNativeZoom: 17, maxZoom: 19, attribution: '&copy; Esri &middot; OSM' }).addTo(map);
              if (pts.length > 0) {
                for (let i = 1; i < pts.length; i++) {
                  const a = pts[i-1], b = pts[i];
                  const seg = L.polyline([[a.lat, a.lon],[b.lat, b.lon]], { color: b.c, weight: 4.5, opacity: 0.92 }).addTo(map);
                  seg.on('click', () => sendIdx(b.i));
                }
                const s0 = pts[0], s1 = pts[pts.length - 1];
                L.circleMarker([s0.lat, s0.lon], { radius:6, color:'#fff', weight:2, fillColor:'#22C55E', fillOpacity:1 }).addTo(map).bindTooltip('Start');
                L.circleMarker([s1.lat, s1.lon], { radius:6, color:'#fff', weight:2, fillColor:'#EF4444', fillOpacity:1 }).addTo(map).bindTooltip('Finish');
                stops.forEach(st => {
                  const stroke = st.gap ? '#94A3B8' : '#FDE047';
                  const fill = st.gap ? '#334155' : '#854D0E';
                  L.circleMarker([st.lat, st.lon], { radius:5.5, color:stroke, weight:2, fillColor:fill, fillOpacity:0.95 }).addTo(map).bindTooltip(st.label);
                });
                evs.forEach(ev => {
                  const col = ev.kind === 'B' ? '#EF4444' : '#38BDF8';
                  const m = L.circleMarker([ev.lat, ev.lon], { radius:5, color:'#fff', weight:1.5, fillColor:col, fillOpacity:0.95 }).addTo(map).bindTooltip(ev.label);
                  m.on('click', () => sendIdx(ev.i));
                });
                const bounds = L.latLngBounds(pts.map(p => [p.lat, p.lon]));
                map.fitBounds(bounds, { padding: [22, 22] });
              } else {
                map.setView([20.5937, 78.9629], 5);
              }
            }
            </script>
            </body>
            </html>
            """;
    }

    public static string BuildAllRoadsMapHtml(IReadOnlyList<IReadOnlyList<TripPoint>> tracks, bool isDark)
    {
        var bg = isDark ? "#0C1422" : "#F1F5F9";
        var tileFilterCss = isDark ? DarkTileFilterCss : string.Empty;

        var simplified = tracks
            .Where(t => t.Count >= 2)
            .Select(t =>
            {
                var step = Math.Max(1, t.Count / 120);
                var arr = new List<double[]>();
                for (int i = 0; i < t.Count; i += step)
                    arr.Add([Math.Round(t[i].Lat, 5), Math.Round(t[i].Lon, 5)]);
                var last = t[^1];
                arr.Add([Math.Round(last.Lat, 5), Math.Round(last.Lon, 5)]);
                return arr;
            })
            .ToList();

        var tracksJson = JsonSerializer.Serialize(simplified);

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
            <meta name="viewport" content="width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no" />
            <link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css" />
            <script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script>
            <style>html,body,#map{margin:0;padding:0;width:100%;height:100%;background:{{bg}};}{{tileFilterCss}}</style>
            </head>
            <body>
            <div id="map"></div>
            <script>
            const tracks = {{tracksJson}};
            if (typeof L !== 'undefined') {
              const map = L.map('map', { zoomControl: true });
              L.tileLayer('{{FreeMapTileUrl}}', { maxNativeZoom: 17, maxZoom: 19, attribution: '&copy; Esri &middot; OSM' }).addTo(map);
              const all = [];
              tracks.forEach(tr => {
                L.polyline(tr, { color: '#00D4B6', weight: 3, opacity: 0.48 }).addTo(map);
                tr.forEach(p => all.push(p));
              });
              if (all.length > 0) map.fitBounds(L.latLngBounds(all), { padding: [20, 20] });
              else map.setView([20.5937, 78.9629], 5);
            }
            </script>
            </body>
            </html>
            """;
    }

    public static string BuildLiveMapHtml(bool isDark)
    {
        var bg = isDark ? "#0C1422" : "#F1F5F9";
        var tileFilterCss = isDark ? DarkTileFilterCss : string.Empty;

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
            <meta name="viewport" content="width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no" />
            <link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css" />
            <script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script>
            <style>html,body,#map{margin:0;padding:0;width:100%;height:100%;background:{{bg}};}{{tileFilterCss}}</style>
            </head>
            <body>
            <div id="map"></div>
            <script>
            let map, line, marker;
            if (typeof L !== 'undefined') {
              map = L.map('map', { zoomControl: false, attributionControl: false }).setView([20.5937, 78.9629], 5);
              L.tileLayer('{{FreeMapTileUrl}}', { maxNativeZoom: 17, maxZoom: 19 }).addTo(map);
              line = L.polyline([], { color: '#00D4B6', weight: 4.5, opacity: 0.92 }).addTo(map);
            }
            window.setLiveTrack = function(coords) {
              if (!map || !coords || !coords.length) return;
              line.setLatLngs(coords);
              const last = coords[coords.length - 1];
              if (!marker) {
                marker = L.circleMarker(last, { radius:7, color:'#fff', weight:2.5, fillColor:'#00D4B6', fillOpacity:1 }).addTo(map);
                map.setView(last, 16);
              } else {
                marker.setLatLng(last);
                map.panTo(last, { animate: true });
              }
            };
            </script>
            </body>
            </html>
            """;
    }
}
