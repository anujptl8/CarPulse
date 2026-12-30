using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class TripIntegrationTests
{
    [Fact]
    public void AnalyzeTrack_ComputesDistanceStopsEventsBandsAndFluidity()
    {
        var t0 = new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);
        var pts = new List<TripPoint>();
        double lat = 18.5204;
        double lon = 73.8567;

        // 10 steady points accelerating to ~50 km/h moving north (~0.00028 deg per 2s ≈ 15.5 m/s ≈ 55 km/h)
        for (int i = 0; i < 12; i++)
        {
            lat += 0.00025;
            pts.Add(new TripPoint { TimestampUtc = t0.AddSeconds(i * 2), Lat = lat, Lon = lon, SpeedKmh = 54, AltitudeM = 560 + i * 1.5, AccuracyM = 5 });
        }

        // Sudden hard brake to 5 km/h in 2 seconds
        pts.Add(new TripPoint { TimestampUtc = t0.AddSeconds(24), Lat = lat + 0.00005, Lon = lon, SpeedKmh = 5, AltitudeM = 578, AccuracyM = 5 });

        // 16-minute stop at the same coordinate
        var stopStart = t0.AddSeconds(26);
        for (int m = 0; m <= 16; m++)
        {
            pts.Add(new TripPoint { TimestampUtc = stopStart.AddMinutes(m), Lat = lat + 0.00005, Lon = lon, SpeedKmh = 0, AltitudeM = 578, AccuracyM = 5 });
        }

        // Resume driving
        var afterStop = stopStart.AddMinutes(16);
        for (int i = 1; i <= 5; i++)
        {
            lat += 0.00025;
            pts.Add(new TripPoint { TimestampUtc = afterStop.AddSeconds(i * 2), Lat = lat, Lon = lon, SpeedKmh = 60, AltitudeM = 584, AccuracyM = 5 });
        }

        var metrics = TripAnalyticsService.AnalyzeTrack(pts, stopThresholdMinutes: 15);
        Assert.True(metrics.DistanceKm > 0.4);
        Assert.True(metrics.MaxSpeedKmh >= 54);
        Assert.Equal(55, metrics.CruisingSpeedKmh);
        Assert.Single(metrics.Stops);
        Assert.True(metrics.Stops[0].DurationMinutes >= 15);
        Assert.Contains(metrics.Events, e => e.Kind == TripEventKind.HardBrake);
        Assert.True(metrics.ElevationGainM >= 15);
        Assert.InRange(metrics.FluidityScore, 0, 100);
        Assert.Equal(5, metrics.SpeedBands.Count);
        Assert.InRange(metrics.SpeedBands.Sum(b => b.SharePct), 99.5, 100.5);
    }

    [Fact]
    public void GpxExportAndImport_HidesPrivacyZonesAndRoundTrips()
    {
        var t0 = new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc);
        var home = new PrivacyZone { Name = "Home", Lat = 18.5204, Lon = 73.8567, RadiusMeters = 250 };
        var pts = new List<TripPoint>
        {
            new() { TimestampUtc = t0, Lat = 18.5204, Lon = 73.8567, AltitudeM = 560 }, // inside home
            new() { TimestampUtc = t0.AddSeconds(60), Lat = 18.5260, Lon = 73.8567, AltitudeM = 568 }, // outside (~620m north)
            new() { TimestampUtc = t0.AddSeconds(120), Lat = 18.5310, Lon = 73.8567, AltitudeM = 572 } // outside (~1.18km north)
        };
        var trip = new TripEntry { StartPlace = "Home", EndPlace = "Market", StartedAtUtc = t0, VehicleId = "v1" };

        var gpx = GpxService.ExportGpx(trip, pts, [home]);
        Assert.DoesNotContain("18.5204", gpx);
        Assert.Contains("18.526", gpx);
        Assert.Contains("18.531", gpx);

        var (imported, importedPts) = GpxService.ImportGpx(gpx, "v1");
        Assert.Equal("Home → Market", imported.Title);
        Assert.Equal("GPX", imported.Source);
        Assert.Equal(2, importedPts.Count);
        Assert.True(imported.DistanceKm > 0.4);
    }

    [Fact]
    public void SearchTrips_SupportsDistanceDatesAndTypoTolerance()
    {
        var now = new DateTime(2026, 12, 26, 12, 0, 0);
        var trips = new List<TripEntry>
        {
            new() { StartPlace = "Baner", EndPlace = "Hinjewadi", Tags = "Commute", Notes = "Office commute", DistanceKm = 14, StartedAtUtc = now.AddDays(-1).ToUniversalTime() },
            new() { StartPlace = "Pune", EndPlace = "Mumbai", Tags = "Road Trip", DistanceKm = 148, StartedAtUtc = new DateTime(2026, 10, 12, 7, 0, 0).ToUniversalTime() },
            new() { StartPlace = "Home", EndPlace = "Market", DistanceKm = 4, StartedAtUtc = now.AddDays(-4).ToUniversalTime() }
        };

        Assert.Single(TripAnalyticsService.SearchTrips(trips, "over 50 km", now));
        Assert.Equal("Pune → Mumbai", TripAnalyticsService.SearchTrips(trips, "12 oct", now)[0].Title);
        Assert.Equal("Baner → Hinjewadi", TripAnalyticsService.SearchTrips(trips, "yesterday", now)[0].Title);
        Assert.Equal("Baner → Hinjewadi", TripAnalyticsService.SearchTrips(trips, "offce", now)[0].Title);
        Assert.Equal(2, TripAnalyticsService.SearchTrips(trips, "last week", now).Count);
    }

    [Fact]
    public void InsightsAndMaps_ExcludePassengerAndGenerateValidHtml()
    {
        var t0 = new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);
        var trips = new List<TripEntry>
        {
            new() { StartPlace = "Pune", EndPlace = "Lonavala", DistanceKm = 40, MovingSeconds = 3600, IdleSeconds = 300, CruisingSpeedKmh = 60, MaxSpeedKmh = 85, FluidityScore = 88, StartedAtUtc = t0 },
            new() { StartPlace = "Home", EndPlace = "Station", DistanceKm = 30, MovingSeconds = 2400, IsPassenger = true, StartedAtUtc = t0.AddDays(1) }
        };

        var excl = TripAnalyticsService.ComputePeriodInsights(trips, t0.AddDays(-1), t0.AddDays(5), includePassenger: false);
        Assert.Equal(1, excl.TripCount);
        Assert.Equal(40, excl.TotalDistanceKm);

        var incl = TripAnalyticsService.ComputePeriodInsights(trips, t0.AddDays(-1), t0.AddDays(5), includePassenger: true);
        Assert.Equal(2, incl.TripCount);
        Assert.Equal(70, incl.TotalDistanceKm);

        var samplePts = new List<TripPoint>
        {
            new() { TimestampUtc = t0, Lat = 18.52, Lon = 73.85, SpeedKmh = 30 },
            new() { TimestampUtc = t0.AddSeconds(10), Lat = 18.521, Lon = 73.851, SpeedKmh = 55 }
        };
        var tripHtmlDark = TripAnalyticsService.BuildTripMapHtml(samplePts, [], [], isDark: true);
        var roadsHtmlLight = TripAnalyticsService.BuildAllRoadsMapHtml([samplePts], isDark: false);
        var liveHtmlDark = TripAnalyticsService.BuildLiveMapHtml(isDark: true);

        Assert.Contains("leaflet", tripHtmlDark);
        Assert.Contains("arcgisonline.com", tripHtmlDark);
        Assert.Contains("maxNativeZoom: 17", tripHtmlDark);
        Assert.Contains("invert(", tripHtmlDark);
        Assert.DoesNotContain("cartocdn", tripHtmlDark, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("arcgisonline.com", roadsHtmlLight);
        Assert.DoesNotContain("cartocdn", roadsHtmlLight, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("invert(", roadsHtmlLight);

        Assert.Contains("setLiveTrack", liveHtmlDark);
        Assert.Contains("arcgisonline.com", liveHtmlDark);
        Assert.DoesNotContain("cartocdn", liveHtmlDark, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("https://www.google.com/maps/", TripAnalyticsService.BuildGoogleMapsUrl(18.52, 73.85));
    }

    [Fact]
    public void Backup_RoundTripsTripTracksPrivacyZonesAndParkedLocations()
    {
        var backup = new CarPulseBackup
        {
            SchemaVersion = 3,
            Vehicles = [new Vehicle { Name = "Brezza", AutoRecordOnBluetooth = true, BluetoothDeviceAddress = "AA:BB:CC:DD:EE:FF", BluetoothDeviceName = "Car BT" }],
            PrivacyZones = [new PrivacyZone { Name = "Home", Lat = 18.5, Lon = 73.8, RadiusMeters = 250 }],
            SavedPlaces = [new SavedPlace { Name = "Viveknagar", Lat = 19.654, Lon = 73.138, RadiusMeters = 150 }],
            ParkedLocations = [new ParkedLocation { VehicleId = "v1", Lat = 18.52, Lon = 73.85, PlaceLabel = "Office" }],
            TripTracks = [new TripTrackBackup { TripId = "t1", Points = [new TripPoint { Lat = 18.5, Lon = 73.8, TimestampUtc = DateTime.UtcNow }] }]
        };
        var round = BackupService.Deserialize(BackupService.Serialize(backup));
        Assert.True(round.Vehicles[0].AutoRecordOnBluetooth);
        Assert.Equal("Car BT", round.Vehicles[0].BluetoothDeviceName);
        Assert.Single(round.PrivacyZones);
        Assert.Single(round.SavedPlaces);
        Assert.Equal("Viveknagar", round.SavedPlaces[0].Name);
        Assert.Equal(150, round.SavedPlaces[0].RadiusMeters);
        Assert.Single(round.ParkedLocations);
        Assert.Single(round.TripTracks);
    }

    [Fact]
    public void TripTitle_KeepsFullerLabelWhenShortNamesMatchAndShortensDistinctNames()
    {
        var sameVillage = new TripEntry { StartPlace = "Sapane, Wada", EndPlace = "Sapane, Wada" };
        Assert.Equal("Sapane, Wada → Sapane, Wada", sameVillage.Title);

        var sameShortDiffArea = new TripEntry { StartPlace = "Sapane, Wada", EndPlace = "Sapane, Palghar" };
        Assert.Equal("Sapane, Wada → Sapane, Palghar", sameShortDiffArea.Title);

        var distinctPlaces = new TripEntry { StartPlace = "Viveknagar, Wada", EndPlace = "Khandeshwari Naka, Wada" };
        Assert.Equal("Viveknagar → Khandeshwari Naka", distinctPlaces.Title);

        var bareSame = new TripEntry { StartPlace = "Wada", EndPlace = "Wada" };
        Assert.Equal("Wada → Wada", bareSame.Title);
    }

    [Fact]
    public void ClubTripSequence_MergesThreeShortErrandLegs_KeepsGapStopsOutOfIdle_AndSplits()
    {
        var t0 = new DateTime(2026, 12, 27, 4, 0, 0, DateTimeKind.Utc);
        List<TripPoint> MakeLeg(DateTime start, double startLat, double dLat, int count)
        {
            var pts = new List<TripPoint>();
            for (int i = 0; i < count; i++)
                pts.Add(new TripPoint { TimestampUtc = start.AddSeconds(i * 10), Lat = startLat + dLat * i, Lon = 73.14, SpeedKmh = 22, AccuracyM = 6 });
            return pts;
        }

        // Leg 1: Home -> Market (~2.2 km in 6 min)
        var p1 = MakeLeg(t0, 19.650, 0.00055, 36);
        // Leg 2: 30 min shopping gap, then halfway (~1.1 km)
        var p2 = MakeLeg(p1[^1].TimestampUtc.AddMinutes(30), p1[^1].Lat, -0.00055, 19);
        // Leg 3: 20 min stop, then home (~1.1 km)
        var p3 = MakeLeg(p2[^1].TimestampUtc.AddMinutes(20), p2[^1].Lat, -0.00055, 19);

        TripEntry BuildTrip(string id, List<TripPoint> pts, string sPlace, string ePlace)
        {
            var m = TripAnalyticsService.AnalyzeTrack(pts, 15);
            var t = new TripEntry
            {
                Id = id, VehicleId = "v1",
                StartPlace = sPlace, EndPlace = ePlace,
                StartedAtUtc = pts[0].TimestampUtc, EndedAtUtc = pts[^1].TimestampUtc,
                StartLat = pts[0].Lat, StartLon = pts[0].Lon, EndLat = pts[^1].Lat, EndLon = pts[^1].Lon,
                RecordedViaGps = true, Source = "AutoBT", LegCount = 1, LastLegDistanceKm = m.DistanceKm
            };
            TripAnalyticsService.ApplyMetricsToTrip(t, m);
            return t;
        }

        var t1 = BuildTrip("t1", p1, "Wada", "Market");
        var t2 = BuildTrip("t2", p2, "Market", "Shop");
        var t3 = BuildTrip("t3", p3, "Shop", "Wada");

        // Reject when gap exceeds limit
        Assert.False(TripAnalyticsService.CanClubTrips(t1, t2, maxLegKm: 20, maxGapMinutes: 15, maxSpanMinutes: 240));
        // Reject when leg exceeds limit
        Assert.False(TripAnalyticsService.CanClubTrips(t1, t2, maxLegKm: 1.0, maxGapMinutes: 120, maxSpanMinutes: 240));

        var (kept, deleted, merges, _) = TripAnalyticsService.ClubTripSequence([(t1, p1), (t2, p2), (t3, p3)], maxLegKm: 20, maxGapMinutes: 120, maxSpanMinutes: 240);
        Assert.Single(kept);
        Assert.Equal(2, deleted.Count);
        Assert.Equal(2, merges);

        var (merged, mergedPts) = kept[0];
        Assert.Equal(3, merged.LegCount);
        Assert.Equal("Wada", merged.StartPlace);
        Assert.Equal("Wada", merged.EndPlace);
        Assert.Equal("Wada → Wada", merged.Title);
        Assert.Equal(0, merged.IdleSeconds); // Shopping gaps must not count as engine idle!

        var analyzed = TripAnalyticsService.AnalyzeTrack(mergedPts, stopThresholdMinutes: 2);
        Assert.Equal(2, analyzed.Stops.Count);
        Assert.All(analyzed.Stops, s => Assert.True(s.IsGapStop));

        var (partA, partB) = TripAnalyticsService.SplitTrackAtStop(mergedPts, analyzed.Stops[0]);
        Assert.True(partA.Count >= 2);
        Assert.True(partB.Count >= 2);
    }

    [Fact]
    public void AnalyzeTrack_RejectsSingleGpsSpeedSpikeAndCoarseFixes()
    {
        var t0 = new DateTime(2026, 12, 27, 6, 0, 0, DateTimeKind.Utc);
        var pts = new List<TripPoint>();
        double lat = 19.650;
        for (int i = 0; i < 15; i++)
        {
            lat += 0.00011; // ~12m per 2s ≈ 22 km/h
            pts.Add(new TripPoint { TimestampUtc = t0.AddSeconds(i * 2), Lat = lat, Lon = 73.14, SpeedKmh = 22, AccuracyM = 6 });
        }
        // Inject single-point GPS speed spike & coarse cell-tower jump
        pts.Insert(7, new TripPoint { TimestampUtc = t0.AddSeconds(13), Lat = lat + 0.0004, Lon = 73.14, SpeedKmh = 105, AccuracyM = 6 });
        pts.Insert(10, new TripPoint { TimestampUtc = t0.AddSeconds(19), Lat = lat + 0.002, Lon = 73.14, SpeedKmh = 160, AccuracyM = 65 });

        var metrics = TripAnalyticsService.AnalyzeTrack(pts);
        Assert.InRange(metrics.MaxSpeedKmh, 18, 25.5);
    }

    [Fact]
    public void ClubTrip_SeparatesEngineOffShoppingGapFromEngineOnIdle_AndUsesDriveTimeForAvgSpeed()
    {
        var t0 = new DateTime(2026, 12, 27, 4, 0, 0, DateTimeKind.Utc);
        var pts1 = new List<TripPoint>();
        double lat = 19.650;
        // Leg 1: 5 min driving (~2 km) + 60 s real engine-ON idle at traffic light
        for (int i = 0; i < 30; i++)
        {
            lat += 0.0006;
            pts1.Add(new TripPoint { TimestampUtc = t0.AddSeconds(i * 10), Lat = lat, Lon = 73.14, SpeedKmh = 24, AccuracyM = 6 });
        }
        var idleStart = pts1[^1].TimestampUtc;
        for (int i = 1; i <= 6; i++)
        {
            pts1.Add(new TripPoint { TimestampUtc = idleStart.AddSeconds(i * 10), Lat = lat, Lon = 73.14, SpeedKmh = 0, AccuracyM = 6 });
        }

        // Car turned OFF (Bluetooth disconnected) for 20 minutes while shopping
        var leg2Start = pts1[^1].TimestampUtc.AddMinutes(20);
        var pts2 = new List<TripPoint>();
        for (int i = 0; i < 30; i++)
        {
            lat -= 0.0006;
            pts2.Add(new TripPoint { TimestampUtc = leg2Start.AddSeconds(i * 10), Lat = lat, Lon = 73.14, SpeedKmh = 24, AccuracyM = 6 });
        }

        TripEntry Build(string id, List<TripPoint> pts, string s, string e)
        {
            var m = TripAnalyticsService.AnalyzeTrack(pts, 15);
            var tr = new TripEntry
            {
                Id = id, VehicleId = "v1", StartPlace = s, EndPlace = e,
                StartedAtUtc = pts[0].TimestampUtc, EndedAtUtc = pts[^1].TimestampUtc,
                StartLat = pts[0].Lat, StartLon = pts[0].Lon, EndLat = pts[^1].Lat, EndLon = pts[^1].Lon,
                RecordedViaGps = true, Source = "AutoBT", LegCount = 1, LastLegDistanceKm = m.DistanceKm
            };
            TripAnalyticsService.ApplyMetricsToTrip(tr, m);
            return tr;
        }

        var t1 = Build("l1", pts1, "Home", "Shop");
        var t2 = Build("l2", pts2, "Shop", "Home");
        var (merged, mergedPts) = TripAnalyticsService.MergeTwoTrips(t1, pts1, t2, pts2);

        Assert.InRange(merged.IdleSeconds, 50, 70);           // ~60s real engine-ON idle, NOT 21 min
        Assert.InRange(merged.ParkedOffSeconds, 1190, 1210); // ~20 min engine-OFF shopping gap
        Assert.InRange(merged.AvgSpeedKmh, 18, 25);          // Based on ~11 min drive, NOT ~31 min span

        var analyzed = TripAnalyticsService.AnalyzeTrack(mergedPts, stopThresholdMinutes: 2);
        Assert.Contains(analyzed.Stops, s => s.IsGapStop && s.Label.Contains("Engine off", StringComparison.OrdinalIgnoreCase) && s.DurationMinutes >= 19);

        var insights = TripAnalyticsService.ComputePeriodInsights([merged], t0.AddHours(-1), t0.AddHours(2));
        Assert.InRange(insights.TotalIdleSeconds, 50, 70);
        Assert.InRange(insights.TotalParkedOffSeconds, 1190, 1210);

        // Short 90s ignition-off gap should also land in ParkedOffSeconds, not IdleSeconds
        var shortGapStart = pts1[^1].TimestampUtc.AddSeconds(90);
        var ptsShort = pts2.Select((p, idx) => new TripPoint
        {
            TimestampUtc = shortGapStart.AddSeconds(idx * 10),
            Lat = p.Lat, Lon = p.Lon, SpeedKmh = p.SpeedKmh, AccuracyM = p.AccuracyM
        }).ToList();
        var tShort = Build("l3", ptsShort, "Shop", "Home");
        var (mergedShort, _) = TripAnalyticsService.MergeTwoTrips(t1, pts1, tShort, ptsShort);
        Assert.InRange(mergedShort.ParkedOffSeconds, 85, 95);
        Assert.InRange(mergedShort.IdleSeconds, 50, 70);
    }

    [Fact]
    public void AnalyzeTrack_ShortDriveWithZigZagOrDropout_NeverReportsAvgAboveMaxSpeed()
    {
        var t0 = new DateTime(2026, 12, 30, 13, 0, 0, DateTimeKind.Utc);
        var pts = new List<TripPoint>();
        double lat = 19.650;
        double lon = 73.140;

        // 2m 30s drive with hardware speed <= 49 km/h and east-west multipath zig-zag
        for (int i = 0; i <= 15; i++)
        {
            lat += 0.0012;
            lon += (i % 2 == 0 ? 0.00025 : -0.00025);
            pts.Add(new TripPoint { TimestampUtc = t0.AddSeconds(i * 10), Lat = lat, Lon = lon, SpeedKmh = 49, AccuracyM = 8 });
        }

        // Add a 90s GPS dropout moving 1.1 km (previously clamped dt to 60s -> inflated avg speed!)
        pts.Add(new TripPoint { TimestampUtc = t0.AddSeconds(240), Lat = lat + 0.010, Lon = lon, SpeedKmh = 48, AccuracyM = 8 });

        var m = TripAnalyticsService.AnalyzeTrack(pts);
        Assert.True(m.MaxSpeedKmh <= 49.1);
        Assert.True(m.AvgSpeedKmh <= m.MaxSpeedKmh, $"Avg {m.AvgSpeedKmh} exceeded Max {m.MaxSpeedKmh}");
        Assert.True(m.MovingAvgSpeedKmh <= m.MaxSpeedKmh, $"MovingAvg {m.MovingAvgSpeedKmh} exceeded Max {m.MaxSpeedKmh}");
    }
}
