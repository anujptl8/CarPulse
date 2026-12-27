using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV3Tests
{
    private static readonly DateTime BaseTime = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ConditionAnalytics_GroupsWeightedMileageByTag()
    {
        var entries = new List<FuelEntry>
        {
            new() { Id = "1", OccurredAtUtc = BaseTime, OdometerKm = 1000, VolumeLiters = 30, TotalCost = 3000, IsFullTank = true },
            new() { Id = "2", OccurredAtUtc = BaseTime.AddDays(5), OdometerKm = 1300, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true, DrivingTags = "City, A/C" },
            new() { Id = "3", OccurredAtUtc = BaseTime.AddDays(12), OdometerKm = 1740, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true, DrivingTags = "Highway, A/C" }
        };

        var stats = ConditionAnalytics.ComputeByTag(entries).ToDictionary(s => s.Tag, StringComparer.OrdinalIgnoreCase);

        Assert.Equal(15.0, stats["City"].AvgKmPerLiter, 3);
        Assert.Equal(22.0, stats["Highway"].AvgKmPerLiter, 3);
        // Weighted A/C across both spans: (300 + 440) / (20 + 20) = 740 / 40 = 18.5
        Assert.Equal(18.5, stats["A/C"].AvgKmPerLiter, 3);
        Assert.Equal(2, stats["A/C"].Count);
    }

    [Fact]
    public void Dashboard_Last6MonthsPeriod_FiltersOlderEntries()
    {
        var now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var entries = new List<FuelEntry>
        {
            new() { Id = "old", OccurredAtUtc = now.AddMonths(-8), OdometerKm = 1000, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true },
            new() { Id = "in1", OccurredAtUtc = now.AddMonths(-4), OdometerKm = 1300, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true },
            new() { Id = "in2", OccurredAtUtc = now.AddMonths(-1), OdometerKm = 1650, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true }
        };

        var s6 = DashboardAggregator.Build(null, entries, [], DashboardPeriod.Last6Months, now);
        Assert.Equal(2, s6.FillUpCount);
        Assert.Equal(4000, s6.TotalFuelCost, 2);
    }

    [Fact]
    public void BackupV3_RoundTripsDocumentsSpecsAndTyres_AndReadsV1()
    {
        var backup = new CarPulseBackup
        {
            Vehicles = [new Vehicle { Id = "v1", Name = "Brezza" }],
            Documents = [new VehicleDocument { Id = "d1", VehicleId = "v1", DocType = "PUC", Title = "PUC Cert", ExpiryDateUtc = BaseTime.AddMonths(6) }],
            Specs = [new VehicleSpecs { VehicleId = "v1", EngineOilGrade = "5W-30", RecommendedFrontPsi = 33, TyreSize = "215/60 R16" }],
            TyreLogs = [new TyreLog { Id = "t1", VehicleId = "v1", ActionType = "Rotation", FrontLeftPsi = 33, RearRightPsi = 32, OdometerKm = 60000 }]
        };

        var json = BackupService.Serialize(backup);
        var restored = BackupService.Deserialize(json);
        Assert.Equal(CarPulseBackup.CurrentSchemaVersion, restored.SchemaVersion);
        Assert.Single(restored.Documents);
        Assert.Equal("5W-30", restored.Specs[0].EngineOilGrade);
        Assert.Equal(33, restored.TyreLogs[0].FrontLeftPsi);

        // V1 backward compatibility check
        var v1Json = "{\"schemaVersion\":1,\"vehicles\":[{\"id\":\"v1\",\"name\":\"Old\"}]}";
        var v1 = BackupService.Deserialize(v1Json);
        Assert.Empty(v1.Documents);
        Assert.Empty(v1.Specs);
        Assert.Empty(v1.TyreLogs);
        Assert.Empty(v1.Trips);
    }

    [Fact]
    public void ServiceTemplates_ContainsCoreStarterChecklist()
    {
        Assert.True(ServiceTemplates.Defaults.Count >= 10);
        Assert.Contains(ServiceTemplates.Defaults, t => t.Title.Contains("Oil"));
        Assert.Contains(ServiceTemplates.Defaults, t => t.Title.Contains("Tyre Rotation"));
        Assert.Contains(ServiceTemplates.Defaults, t => t.Title.Contains("Insurance"));
    }
}
