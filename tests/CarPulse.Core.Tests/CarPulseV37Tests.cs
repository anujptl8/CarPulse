using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV37Tests
{
    private static readonly DateTime BaseTime = new(2026, 10, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void UpgradesGroup_CategoriesExist_AndRoutineMaintenanceExcludesUpgrades()
    {
        var defaults = ExpenseCategory.CreateDefaults();
        Assert.True(defaults.Count(c => c.Group == ExpenseGroup.Upgrade) >= 6);
        Assert.Contains(defaults, c => c.Id == "upg_dashcam");

        var fuel = new List<FuelEntry>
        {
            new() { Id = "f1", OccurredAtUtc = BaseTime, OdometerKm = 10000, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true },
            new() { Id = "f2", OccurredAtUtc = BaseTime.AddDays(10), OdometerKm = 10400, VolumeLiters = 20, TotalCost = 2000, IsFullTank = true }
        };
        var exp = new List<ExpenseEntry>
        {
            new() { Id = "e1", Group = ExpenseGroup.Service, Title = "Oil Change", TotalCost = 2000, OccurredAtUtc = BaseTime.AddDays(3) },
            new() { Id = "e2", Group = ExpenseGroup.Upgrade, Title = "70mai Dashcam", TotalCost = 8000, OccurredAtUtc = BaseTime.AddDays(4) },
            new() { Id = "e3", Group = ExpenseGroup.Other, Title = "Tolls", TotalCost = 400, OccurredAtUtc = BaseTime.AddDays(5) }
        };

        var sum = DashboardAggregator.Build(null, fuel, exp, DashboardPeriod.AllTime, BaseTime.AddDays(12));
        Assert.Equal(8000, sum.TotalUpgradeCost, 2);
        Assert.Equal(14400, sum.TotalSpend, 2); // 4000 fuel + 2000 srv + 8000 upg + 400 other
        // ServiceCostPerKm stays strictly (Service + Parts) / distance = 2000 / 400 = 5.0 (excludes ₹8000 dashcam!)
        Assert.Equal(5.0, sum.ServiceCostPerKm!.Value, 3);
        Assert.Equal(8000, sum.MonthlySpendSeries.Sum(b => b.UpgradeCost), 2);
    }

    [Fact]
    public void CsvImport_ParsesUpgradeGroupAndInfersMods()
    {
        var csv = """
            ## Costs
            Date,Group,Category,Title,TotalCost
            2026-10-05,Upgrade,Dashcam,"Front/Rear Dashcam",9500
            2026-10-06,,Accessories,"Ceramic coating",15000
            """;
        var res = CsvImportService.ImportCsv(csv, "v1", new AppSettings());
        Assert.Equal(2, res.ExpenseEntries.Count);
        Assert.All(res.ExpenseEntries, e => Assert.Equal(ExpenseGroup.Upgrade, e.Group));
    }

    [Fact]
    public void Checklists_And_Planner_RoundTripInBackup_WithV1Compatibility()
    {
        var lists = ChecklistDefaults.CreateForVehicle("v1");
        Assert.True(lists.Count >= 5);
        Assert.Contains(lists, c => c.Title.Contains("Highway"));
        Assert.Contains(lists, c => c.Title.Contains("Monsoon"));
        Assert.All(lists, c => Assert.NotEmpty(c.Items));

        var backup = new CarPulseBackup
        {
            Vehicles = [new Vehicle { Id = "v1", Name = "Brezza", Make = "Maruti Suzuki", Model = "Brezza", Variant = "ZXi+", Transmission = "6AT" }],
            PlannerTasks = [new PlannerTask { Id = "p1", VehicleId = "v1", Title = "Dashcam", TargetGroup = ExpenseGroup.Upgrade, Priority = PlannerPriority.High, Status = PlannerStatus.InProgress, EstimatedCost = 8500 }],
            Checklists = lists
        };

        var restored = BackupService.Deserialize(BackupService.Serialize(backup));
        Assert.Equal("ZXi+", restored.Vehicles[0].Variant);
        Assert.Equal("6AT", restored.Vehicles[0].Transmission);
        Assert.Single(restored.PlannerTasks);
        Assert.Equal(ExpenseGroup.Upgrade, restored.PlannerTasks[0].TargetGroup);
        Assert.Equal(lists.Count, restored.Checklists.Count);

        var v1 = BackupService.Deserialize("{\"schemaVersion\":1,\"vehicles\":[{\"id\":\"v1\",\"name\":\"Old\"}]}");
        Assert.Empty(v1.PlannerTasks);
        Assert.Empty(v1.Checklists);
    }

    [Fact]
    public void IndianCarCatalog_ParsesVariantsAndMapsSpecsCorrectly()
    {
        Assert.Contains("Maruti Suzuki", IndianCarCatalogService.PopularBrandsOrdered);
        Assert.Contains("Brezza", IndianCarCatalogService.DefaultModelsByBrand["Maruti Suzuki"]);
        Assert.True(IndianCarCatalogService.IsTrustedCatalogUrl(IndianCarCatalogService.CatalogueUrl));
        Assert.False(IndianCarCatalogService.IsTrustedCatalogUrl("http://huggingface.co/test.json"));
        Assert.False(IndianCarCatalogService.IsTrustedCatalogUrl("https://evil.example.com/catalogue.json"));

        var sampleJson = """
            {
              "dataAsOf": "2026-12-13",
              "attribution": { "creditLine": "Data: VariantWise (variantwise.com), CC BY 4.0" },
              "models": [
                {
                  "id": "maruti-brezza",
                  "brand": "Maruti Suzuki",
                  "name": "Brezza",
                  "bodyType": "Subcompact SUV",
                  "bodyStyle": "suv",
                  "seats": 5,
                  "fuelTankL": 48,
                  "bootLitres": 328,
                  "warrantyYears": 3,
                  "warrantyKm": 100000,
                  "engines": [
                    { "id": "k15c", "name": "1.5L K15C", "displacementCc": 1462, "fuel": "petrol", "powerPs": 103, "torqueNm": 139, "driveType": "FWD", "officialEfficiency": 19.8 },
                    { "id": "k15c-cng", "name": "1.5L S-CNG", "displacementCc": 1462, "fuel": "cng", "powerPs": 88, "torqueNm": 121.5, "driveType": "FWD" }
                  ],
                  "trims": [
                    { "id": "zxi-plus", "name": "ZXi+" },
                    { "id": "vxi", "name": "VXi" }
                  ],
                  "variants": [
                    { "id": "zxi-plus-at", "trimId": "zxi-plus", "engineId": "k15c", "transmission": "6AT", "price": 13.59 },
                    { "id": "vxi-cng", "trimId": "vxi", "engineId": "k15c-cng", "transmission": "5MT", "price": 10.65 }
                  ]
                }
              ]
            }
            """;

        var ds = IndianCarCatalogService.ParseCatalogueJson(sampleJson);
        Assert.Equal("2026-12-13", ds.DataAsOf);
        Assert.Single(ds.Models);
        var model = ds.Models[0];
        Assert.Equal(2, model.Variants.Count);
        Assert.Equal(48, model.FuelTankL);
        Assert.Equal(VehicleType.SuvTruck, IndianCarCatalogService.MapVehicleType(model.BodyStyle, model.BodyType));
        Assert.Equal("ZXi+ · 1.5L K15C · 6AT · ₹13.59L", model.Variants[0].DisplayLabel);
        Assert.True(IndianCarCatalogService.IsLikelyFactoryBiFuelCng(model.Variants[1].Fuel));
        var summary = IndianCarCatalogService.BuildSpecsSummary(model, model.Variants[0]);
        Assert.Contains("103 PS", summary);
        Assert.Contains("Claimed 19.8 km/L", summary);
        Assert.Contains("Tank 48 L", summary);
    }
}
