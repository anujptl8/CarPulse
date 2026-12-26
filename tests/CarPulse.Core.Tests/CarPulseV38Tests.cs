using CarPulse.Core.Models;
using CarPulse.Core.Services;

namespace CarPulse.Core.Tests;

public class CarPulseV38Tests
{
    [Fact]
    public void HistoricalCsv_MergesVitaraBrezzaDieselIntoBrezza_AndFiltersByFuel()
    {
        var currentJson = """
            {
              "dataAsOf": "2026-12-13",
              "models": [
                {
                  "id": "maruti-brezza",
                  "brand": "Maruti Suzuki",
                  "name": "Brezza",
                  "bodyStyle": "suv",
                  "fuelTankL": 48,
                  "engines": [{ "id": "k15c", "name": "1.5L K15C", "fuel": "petrol", "powerPs": 103 }],
                  "trims": [{ "id": "zxi", "name": "ZXi" }],
                  "variants": [{ "id": "zxi-mt", "trimId": "zxi", "engineId": "k15c", "transmission": "6MT", "price": 11.1 }]
                }
              ]
            }
            """;

        var csv = """
            Make,Model,Price,Year,Kilometer,Fuel Type,Transmission,Location,Color,Owner,Seller Type,Engine,Max Power,Max Torque,Drivetrain,Length,Width,Height,Seating Capacity,Fuel Tank Capacity
            Maruti Suzuki,Vitara Brezza ZDi Plus,850000,2018,45000,Diesel,Manual,Pune,Grey,First,Individual,1248 cc,89 bhp @ 4000 rpm,200 Nm @ 1750 rpm,FWD,3995,1790,1640,5.0,48.0
            Maruti Suzuki,Vitara Brezza ZDi Plus AGS,920000,2019,38000,Diesel,Automatic,Delhi,White,First,Individual,1248 cc,89 bhp @ 4000 rpm,200 Nm @ 1750 rpm,FWD,3995,1790,1640,5.0,48.0
            Maruti Suzuki,Vitara Brezza ZDi Plus,810000,2017,52000,Diesel,Manual,Mumbai,Blue,First,Individual,1248 cc,89 bhp @ 4000 rpm,200 Nm @ 1750 rpm,FWD,3995,1790,1640,5.0,48.0
            Ford,Ecosport Titanium 1.5 TDCi,780000,2019,40000,Diesel,Manual,Pune,Silver,First,Individual,1498 cc,99 bhp @ 3750 rpm,215 Nm @ 1750 rpm,FWD,3998,1765,1647,5.0,52.0
            """;

        var current = IndianCarCatalogService.ParseCatalogueJson(currentJson);
        var hist = IndianCarCatalogService.ParseHistoricalCsv(csv);
        var merged = IndianCarCatalogService.MergeCatalogs(current, hist);

        var brezza = Assert.Single(merged.Models, m => m.Brand == "Maruti Suzuki" && m.Name == "Brezza");
        var fuels = IndianCarCatalogService.GetAvailableFuels(brezza);
        Assert.Equal(["Petrol", "Diesel"], fuels);

        var dieselVariants = IndianCarCatalogService.FilterVariantsByFuel(brezza, "Diesel");
        Assert.Equal(2, dieselVariants.Count); // deduplicated ZDi Plus Manual + ZDi Plus AGS Automatic
        Assert.All(dieselVariants, v =>
        {
            Assert.True(v.IsHistorical);
            Assert.Contains("Older", v.DisplayLabel);
            Assert.Equal(48.0, v.TankCapacityOverrideL);
        });

        // Discontinued brand model also present
        var ecosport = Assert.Single(merged.Models, m => m.Brand == "Ford" && m.Name == "EcoSport");
        Assert.Single(ecosport.Variants);
        Assert.Equal(52.0, ecosport.FuelTankL);
        Assert.True(IndianCarCatalogService.IsTrustedCatalogUrl(IndianCarCatalogService.HistoricalCsvUrl));
    }

    [Fact]
    public void VehicleManualService_ResolvesOfficialPortals_AndParsesArchiveResults()
    {
        var v = new Vehicle { Name = "Brezza", Make = "Maruti Suzuki", Model = "Brezza", Variant = "ZDi+", Year = 2018 };
        Assert.Equal("https://www.marutisuzuki.com/support/car-manuals", VehicleManualService.GetOfficialPortalUrl(v.Make));
        Assert.Null(VehicleManualService.GetOfficialPortalUrl("UnknownBrand"));
        Assert.Contains("owners%20manual%20PDF", VehicleManualService.BuildWebManualSearchUrl(v), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("archive.org/advancedsearch.php", VehicleManualService.BuildArchiveOrgSearchUrl(v));

        var archiveJson = """
            {
              "response": {
                "docs": [
                  { "identifier": "maruti-alto-manual", "title": "Maruti Suzuki Alto Service Manual", "year": 2002 }
                ]
              }
            }
            """;
        var parsed = VehicleManualService.ParseArchiveOrgResults(archiveJson);
        Assert.Single(parsed);
        Assert.Equal("https://archive.org/details/maruti-alto-manual", parsed[0].Url);
        Assert.Contains("2002", parsed[0].Subtitle);
        Assert.True(VehicleManualService.IsSafeHttpsUrl(parsed[0].Url));
        Assert.False(VehicleManualService.IsSafeHttpsUrl("http://example.com/manual.pdf"));
    }

    [Fact]
    public void DetailedSpecsCsv_IncludesBrezzaZdiAgs_FixesTypo_DedupsAndResolvesModel()
    {
        var detailedCsv = """
            Make,Model,Variant,Fuel_Type,Type,Gears,Displacement,Power,Torque,Drivetrain,Seating_Capacity,Fuel_Tank_Capacity,ARAI_Certified_Mileage,Boot_Space,Ground_Clearance,Front_Tyre_&_Rim,Wheels_Size,Body_Type,Battery
            Maruti Suzuki,Vitara Brezza,Zdi Ags,Diesel,Automatic,5,1248 cc,90PS@4000rpm,200Nm@1750rpm,FWD,5,48 litres,24.3 km/litre,328 litres,198 mm,215/60R16,215/60R16,SUV,
            Maruti Suzuki,Vitara Brezza,Zdi+ Ags,Diesel,Manual,5,1248 cc,90PS@4000rpm,200Nm@1750rpm,FWD,5,48 litres,24.3 km/litre,328 litres,198 mm,215/60R16,215/60R16,SUV,
            Maruti Suzuki R,Wagon,VXi,Petrol,Manual,5,998 cc,67PS@5500rpm,90Nm@3500rpm,FWD,5,32 litres,21.79 km/litre,341 litres,165 mm,165/70R14,165/70R14,Hatchback,
            """;

        var histCsv = """
            Make,Model,Price,Year,Kilometer,Fuel Type,Transmission,Location,Color,Owner,Seller Type,Engine,Max Power,Max Torque,Drivetrain,Length,Width,Height,Seating Capacity,Fuel Tank Capacity
            Maruti Suzuki,Vitara Brezza ZDi Plus AGS,920000,2019,38000,Diesel,Automatic,Delhi,White,First,Individual,1248 cc,89 bhp @ 4000 rpm,200 Nm @ 1750 rpm,FWD,3995,1790,1640,5.0,48.0
            """;

        var detailed = IndianCarCatalogService.ParseDetailedSpecsCsv(detailedCsv);
        var hist = IndianCarCatalogService.ParseHistoricalCsv(histCsv);
        var merged = IndianCarCatalogService.MergeCatalogs(null, hist, detailed);

        // Brand & Wagon R alias normalization
        Assert.Contains(merged.Models, m => m.Brand == "Maruti Suzuki" && m.Name == "Wagon R");

        // Resolve messy saved Model "Brezza Zdi AMT" -> Brezza + Zdi Ags variant
        var (brezza, trimHint) = IndianCarCatalogService.ResolveCatalogModel(merged, "Maruti Suzuki", "Brezza Zdi AMT");
        Assert.NotNull(brezza);
        Assert.Equal("Brezza", brezza!.Name);
        Assert.Equal("Zdi AMT", trimHint);
        Assert.Equal(328, brezza.BootLitres);
        Assert.Equal(198, brezza.GroundClearanceMm);

        // Dedup ZDi Plus AGS (v4) against Zdi+ Ags (detailed), keeping richer detailed row
        Assert.Equal(2, brezza.Variants.Count);
        var zdiAgs = IndianCarCatalogService.FindBestVariantMatch(brezza.Variants, trimHint, "");
        Assert.NotNull(zdiAgs);
        Assert.Equal("Zdi Ags", zdiAgs!.TrimName);
        Assert.Equal("5AMT (AGS)", zdiAgs.Transmission);
        Assert.Equal("215/60 R16", zdiAgs.TyreSize);
        Assert.Contains("Tyre 215/60 R16", IndianCarCatalogService.BuildSpecsSummary(brezza, zdiAgs));

        // Zdi+ Ags typo ("Manual" in CSV) corrected to 5AMT (AGS)
        var zdiPlusAgs = Assert.Single(brezza.Variants, v => v.TrimName == "Zdi+ Ags");
        Assert.Equal("5AMT (AGS)", zdiPlusAgs.Transmission);
        Assert.True(IndianCarCatalogService.IsTrustedCatalogUrl(IndianCarCatalogService.DetailedSpecsCsvUrl));
    }
}
