namespace CarPulse.Core.Models;

public sealed class Vehicle
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "My Car";
    public VehicleType Type { get; set; } = VehicleType.Car;
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string Variant { get; set; } = string.Empty;
    public string Transmission { get; set; } = string.Empty;
    public int? Year { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#2563EB";
    public string Vin { get; set; } = string.Empty;
    public FuelType PrimaryFuelType { get; set; } = FuelType.Petrol;
    public FuelType? SecondaryFuelType { get; set; }
    public bool IsBiFuel { get; set; }
    public double? TankCapacityLiters { get; set; }
    public double? SecondaryTankCapacityLiters { get; set; }
    public double InitialOdometerKm { get; set; }
    public DateTime? PurchaseDateUtc { get; set; }
    public DateTime? InsuranceExpiryUtc { get; set; }
    public DateTime? RegistrationExpiryUtc { get; set; }
    public DateTime? EmissionExpiryUtc { get; set; }
    public string PhotoPath { get; set; } = string.Empty;
    public string BluetoothDeviceAddress { get; set; } = string.Empty;
    public string BluetoothDeviceName { get; set; } = string.Empty;
    public bool AutoRecordOnBluetooth { get; set; }
    public int AutoStopStandstillMinutes { get; set; } = 15;
    public string Notes { get; set; } = string.Empty;
    public bool IsArchived { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public string DisplayTitle
    {
        get
        {
            var subtitle = string.Join(" ", new[]
            {
                Year?.ToString(),
                Make,
                Model,
                Variant
            }.Where(s => !string.IsNullOrWhiteSpace(s)));

            return string.IsNullOrWhiteSpace(subtitle) ? Name : $"{Name} ({subtitle})";
        }
    }
}
