using CarPulse.Core.Models;

namespace CarPulse.Core.Services;

public static class UnitConverter
{
    public const double KmPerMile = 1.609344;
    public const double LitersPerUsGallon = 3.785411784;
    public const double LitersPerUkGallon = 4.54609;

    public static double ToKm(double value, DistanceUnit unit) =>
        unit == DistanceUnit.Miles ? value * KmPerMile : value;

    public static double FromKm(double km, DistanceUnit unit) =>
        unit == DistanceUnit.Miles ? km / KmPerMile : km;

    public static double ToLiters(double value, VolumeUnit unit) => unit switch
    {
        VolumeUnit.UsGallons => value * LitersPerUsGallon,
        VolumeUnit.UkGallons => value * LitersPerUkGallon,
        _ => value
    };

    public static double FromLiters(double liters, VolumeUnit unit) => unit switch
    {
        VolumeUnit.UsGallons => liters / LitersPerUsGallon,
        VolumeUnit.UkGallons => liters / LitersPerUkGallon,
        _ => liters
    };

    public static double ConvertPricePerLiterToDisplay(double pricePerLiter, VolumeUnit unit) => unit switch
    {
        VolumeUnit.UsGallons => pricePerLiter * LitersPerUsGallon,
        VolumeUnit.UkGallons => pricePerLiter * LitersPerUkGallon,
        _ => pricePerLiter
    };

    public static double ConvertPricePerDisplayToLiter(double pricePerUnit, VolumeUnit unit) => unit switch
    {
        VolumeUnit.UsGallons => pricePerUnit / LitersPerUsGallon,
        VolumeUnit.UkGallons => pricePerUnit / LitersPerUkGallon,
        _ => pricePerUnit
    };

    public static double ConvertCostPerKmToDisplay(double costPerKm, DistanceUnit unit) =>
        unit == DistanceUnit.Miles ? costPerKm * KmPerMile : costPerKm;

    public static double? ConvertEfficiencyFromKmPerLiter(double? kmPerLiter, EfficiencyUnit unit)
    {
        if (kmPerLiter is null or <= 0 || double.IsNaN(kmPerLiter.Value) || double.IsInfinity(kmPerLiter.Value))
            return null;

        return unit switch
        {
            EfficiencyUnit.LitersPer100Km => 100.0 / kmPerLiter.Value,
            EfficiencyUnit.MpgUs => kmPerLiter.Value * (LitersPerUsGallon / KmPerMile),
            EfficiencyUnit.MpgUk => kmPerLiter.Value * (LitersPerUkGallon / KmPerMile),
            _ => kmPerLiter.Value
        };
    }

    public static string DistanceLabel(DistanceUnit unit) => unit == DistanceUnit.Miles ? "mi" : "km";

    public static string VolumeLabel(VolumeUnit unit) => unit switch
    {
        VolumeUnit.UsGallons => "gal",
        VolumeUnit.UkGallons => "imp gal",
        _ => "L"
    };

    public static string EfficiencyLabel(EfficiencyUnit unit) => unit switch
    {
        EfficiencyUnit.LitersPer100Km => "L/100km",
        EfficiencyUnit.MpgUs => "MPG (US)",
        EfficiencyUnit.MpgUk => "MPG (UK)",
        _ => "km/L"
    };

    public static bool LowerIsBetter(EfficiencyUnit unit) => unit == EfficiencyUnit.LitersPer100Km;

    public static string FormatEfficiency(double? kmPerLiter, EfficiencyUnit unit, bool showThreeDecimals = false)
    {
        var val = ConvertEfficiencyFromKmPerLiter(kmPerLiter, unit);
        var fmt = showThreeDecimals ? "0.000" : "0.0#";
        return val.HasValue ? $"{val.Value.ToString(fmt)} {EfficiencyLabel(unit)}" : "—";
    }
}
