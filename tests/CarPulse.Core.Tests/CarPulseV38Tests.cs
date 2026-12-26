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
}
