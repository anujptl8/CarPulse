using CarPulse.Core.Models;
using SQLite;

namespace CarPulse.App.Data;

[Table("vehicles")]
public sealed class VehicleRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Type { get; set; }
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string Variant { get; set; } = string.Empty;
    public string Transmission { get; set; } = string.Empty;
    public int? Year { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#0D9488";
    public string Vin { get; set; } = string.Empty;
    public int PrimaryFuelType { get; set; }
    public int? SecondaryFuelType { get; set; }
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
    public DateTime CreatedAtUtc { get; set; }

    public Vehicle ToDomain() => new()
    {
        Id = Id, Name = Name, Type = (VehicleType)Type, Make = Make, Model = Model, Variant = Variant, Transmission = Transmission, Year = Year,
        PlateNumber = PlateNumber, ColorHex = ColorHex, Vin = Vin,
        PrimaryFuelType = (FuelType)PrimaryFuelType,
        SecondaryFuelType = SecondaryFuelType.HasValue ? (FuelType)SecondaryFuelType.Value : null,
        IsBiFuel = IsBiFuel, TankCapacityLiters = TankCapacityLiters,
        SecondaryTankCapacityLiters = SecondaryTankCapacityLiters,
        InitialOdometerKm = InitialOdometerKm,
        PurchaseDateUtc = AsUtc(PurchaseDateUtc),
        InsuranceExpiryUtc = AsUtc(InsuranceExpiryUtc),
        RegistrationExpiryUtc = AsUtc(RegistrationExpiryUtc),
        EmissionExpiryUtc = AsUtc(EmissionExpiryUtc),
        PhotoPath = PhotoPath,
        BluetoothDeviceAddress = BluetoothDeviceAddress,
        BluetoothDeviceName = BluetoothDeviceName,
        AutoRecordOnBluetooth = AutoRecordOnBluetooth,
        AutoStopStandstillMinutes = AutoStopStandstillMinutes > 0 ? AutoStopStandstillMinutes : 15,
        Notes = Notes, IsArchived = IsArchived,
        CreatedAtUtc = AsUtc(CreatedAtUtc)
    };

    public static VehicleRow FromDomain(Vehicle v) => new()
    {
        Id = v.Id, Name = v.Name, Type = (int)v.Type, Make = v.Make, Model = v.Model, Variant = v.Variant, Transmission = v.Transmission, Year = v.Year,
        PlateNumber = v.PlateNumber, ColorHex = v.ColorHex, Vin = v.Vin,
        PrimaryFuelType = (int)v.PrimaryFuelType,
        SecondaryFuelType = v.SecondaryFuelType.HasValue ? (int)v.SecondaryFuelType.Value : null,
        IsBiFuel = v.IsBiFuel, TankCapacityLiters = v.TankCapacityLiters,
        SecondaryTankCapacityLiters = v.SecondaryTankCapacityLiters,
        InitialOdometerKm = v.InitialOdometerKm,
        PurchaseDateUtc = v.PurchaseDateUtc,
        InsuranceExpiryUtc = v.InsuranceExpiryUtc,
        RegistrationExpiryUtc = v.RegistrationExpiryUtc,
        EmissionExpiryUtc = v.EmissionExpiryUtc,
        PhotoPath = v.PhotoPath,
        BluetoothDeviceAddress = v.BluetoothDeviceAddress,
        BluetoothDeviceName = v.BluetoothDeviceName,
        AutoRecordOnBluetooth = v.AutoRecordOnBluetooth,
        AutoStopStandstillMinutes = v.AutoStopStandstillMinutes > 0 ? v.AutoStopStandstillMinutes : 15,
        Notes = v.Notes, IsArchived = v.IsArchived,
        CreatedAtUtc = v.CreatedAtUtc
    };

    internal static DateTime AsUtc(DateTime dt) => DateTime.SpecifyKind(dt, DateTimeKind.Utc);
    internal static DateTime? AsUtc(DateTime? dt) => dt.HasValue ? DateTime.SpecifyKind(dt.Value, DateTimeKind.Utc) : null;
}

[Table("fuel_entries")]
public sealed class FuelEntryRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public int TankNumber { get; set; } = 1;
    [Indexed] public DateTime OccurredAtUtc { get; set; }
    public double OdometerKm { get; set; }
    public double VolumeLiters { get; set; }
    public double PricePerLiter { get; set; }
    public double TotalCost { get; set; }
    public bool IsFullTank { get; set; }
    public bool IsMissedFill { get; set; }
    public string FuelGrade { get; set; } = string.Empty;
    public string StationName { get; set; } = string.Empty;
    public string DrivingTags { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string ReceiptPhotoPath { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public double? ComputedDistanceKm { get; set; }
    public double? ComputedSpanDistanceKm { get; set; }
    public double? ComputedSpanVolumeLiters { get; set; }
    public double? ComputedSpanCost { get; set; }
    public double? ComputedKmPerLiter { get; set; }
    public double? ComputedCostPerKm { get; set; }
    public bool IsEfficiencyPending { get; set; }
    public bool IsChainBreak { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public FuelEntry ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, TankNumber = TankNumber,
        OccurredAtUtc = VehicleRow.AsUtc(OccurredAtUtc),
        OdometerKm = OdometerKm, VolumeLiters = VolumeLiters, PricePerLiter = PricePerLiter,
        TotalCost = TotalCost, IsFullTank = IsFullTank, IsMissedFill = IsMissedFill,
        FuelGrade = FuelGrade, StationName = StationName, DrivingTags = DrivingTags,
        PaymentMethod = PaymentMethod, ReceiptPhotoPath = ReceiptPhotoPath, Notes = Notes,
        ComputedDistanceKm = ComputedDistanceKm, ComputedSpanDistanceKm = ComputedSpanDistanceKm,
        ComputedSpanVolumeLiters = ComputedSpanVolumeLiters, ComputedSpanCost = ComputedSpanCost,
        ComputedKmPerLiter = ComputedKmPerLiter, ComputedCostPerKm = ComputedCostPerKm,
        IsEfficiencyPending = IsEfficiencyPending, IsChainBreak = IsChainBreak,
        CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc), UpdatedAtUtc = VehicleRow.AsUtc(UpdatedAtUtc)
    };

    public static FuelEntryRow FromDomain(FuelEntry e) => new()
    {
        Id = e.Id, VehicleId = e.VehicleId, TankNumber = e.TankNumber, OccurredAtUtc = e.OccurredAtUtc,
        OdometerKm = e.OdometerKm, VolumeLiters = e.VolumeLiters, PricePerLiter = e.PricePerLiter,
        TotalCost = e.TotalCost, IsFullTank = e.IsFullTank, IsMissedFill = e.IsMissedFill,
        FuelGrade = e.FuelGrade, StationName = e.StationName, DrivingTags = e.DrivingTags,
        PaymentMethod = e.PaymentMethod, ReceiptPhotoPath = e.ReceiptPhotoPath, Notes = e.Notes,
        ComputedDistanceKm = e.ComputedDistanceKm, ComputedSpanDistanceKm = e.ComputedSpanDistanceKm,
        ComputedSpanVolumeLiters = e.ComputedSpanVolumeLiters, ComputedSpanCost = e.ComputedSpanCost,
        ComputedKmPerLiter = e.ComputedKmPerLiter, ComputedCostPerKm = e.ComputedCostPerKm,
        IsEfficiencyPending = e.IsEfficiencyPending, IsChainBreak = e.IsChainBreak,
        CreatedAtUtc = e.CreatedAtUtc, UpdatedAtUtc = e.UpdatedAtUtc
    };
}

[Table("expense_categories")]
public sealed class ExpenseCategoryRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    public int Group { get; set; }
    public string Name { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = "🔧";
    public bool IsBuiltIn { get; set; }
    public int SortOrder { get; set; }

    public ExpenseCategory ToDomain() => new()
    {
        Id = Id, Group = (ExpenseGroup)Group, Name = Name, IconGlyph = IconGlyph,
        IsBuiltIn = IsBuiltIn, SortOrder = SortOrder
    };

    public static ExpenseCategoryRow FromDomain(ExpenseCategory c) => new()
    {
        Id = c.Id, Group = (int)c.Group, Name = c.Name, IconGlyph = c.IconGlyph,
        IsBuiltIn = c.IsBuiltIn, SortOrder = c.SortOrder
    };
}

[Table("expense_entries")]
public sealed class ExpenseEntryRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public int Group { get; set; }
    public string Title { get; set; } = string.Empty;
    [Indexed] public DateTime OccurredAtUtc { get; set; }
    public double? OdometerKm { get; set; }
    public double? PartsCost { get; set; }
    public double? LaborCost { get; set; }
    public double TotalCost { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public string PartBrand { get; set; } = string.Empty;
    public string PartNumber { get; set; } = string.Empty;
    public DateTime? WarrantyExpiryUtc { get; set; }
    public double? WarrantyExpiryKm { get; set; }
    public string ReceiptPhotoPath { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public ExpenseEntry ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, CategoryId = CategoryId, CategoryName = CategoryName,
        Group = (ExpenseGroup)Group, Title = Title,
        OccurredAtUtc = VehicleRow.AsUtc(OccurredAtUtc),
        OdometerKm = OdometerKm, PartsCost = PartsCost, LaborCost = LaborCost, TotalCost = TotalCost,
        VendorName = VendorName, PartBrand = PartBrand, PartNumber = PartNumber,
        WarrantyExpiryUtc = VehicleRow.AsUtc(WarrantyExpiryUtc), WarrantyExpiryKm = WarrantyExpiryKm,
        ReceiptPhotoPath = ReceiptPhotoPath, Notes = Notes,
        CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc), UpdatedAtUtc = VehicleRow.AsUtc(UpdatedAtUtc)
    };

    public static ExpenseEntryRow FromDomain(ExpenseEntry e) => new()
    {
        Id = e.Id, VehicleId = e.VehicleId, CategoryId = e.CategoryId, CategoryName = e.CategoryName,
        Group = (int)e.Group, Title = e.Title, OccurredAtUtc = e.OccurredAtUtc,
        OdometerKm = e.OdometerKm, PartsCost = e.PartsCost, LaborCost = e.LaborCost, TotalCost = e.TotalCost,
        VendorName = e.VendorName, PartBrand = e.PartBrand, PartNumber = e.PartNumber,
        WarrantyExpiryUtc = e.WarrantyExpiryUtc, WarrantyExpiryKm = e.WarrantyExpiryKm,
        ReceiptPhotoPath = e.ReceiptPhotoPath, Notes = e.Notes,
        CreatedAtUtc = e.CreatedAtUtc, UpdatedAtUtc = e.UpdatedAtUtc
    };
}

[Table("reminders")]
public sealed class ReminderRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public double? IntervalKm { get; set; }
    public int? IntervalMonths { get; set; }
    public double? NextDueOdometerKm { get; set; }
    public DateTime? NextDueDateUtc { get; set; }
    public double? LastCompletedOdometerKm { get; set; }
    public DateTime? LastCompletedDateUtc { get; set; }
    public bool IsRecurring { get; set; }
    public bool IsEnabled { get; set; }
    public bool IsCompleted { get; set; }
    public int SnoozeCount { get; set; }
    public double? EstimatedCost { get; set; }
    public double? AlertLeadKm { get; set; }
    public int? AlertLeadDays { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }

    public Reminder ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, CategoryId = CategoryId, Title = Title,
        IntervalKm = IntervalKm, IntervalMonths = IntervalMonths,
        NextDueOdometerKm = NextDueOdometerKm,
        NextDueDateUtc = VehicleRow.AsUtc(NextDueDateUtc),
        LastCompletedOdometerKm = LastCompletedOdometerKm,
        LastCompletedDateUtc = VehicleRow.AsUtc(LastCompletedDateUtc),
        IsRecurring = IsRecurring, IsEnabled = IsEnabled, IsCompleted = IsCompleted,
        SnoozeCount = SnoozeCount, EstimatedCost = EstimatedCost,
        AlertLeadKm = AlertLeadKm, AlertLeadDays = AlertLeadDays, Notes = Notes,
        CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc)
    };

    public static ReminderRow FromDomain(Reminder r) => new()
    {
        Id = r.Id, VehicleId = r.VehicleId, CategoryId = r.CategoryId, Title = r.Title,
        IntervalKm = r.IntervalKm, IntervalMonths = r.IntervalMonths,
        NextDueOdometerKm = r.NextDueOdometerKm, NextDueDateUtc = r.NextDueDateUtc,
        LastCompletedOdometerKm = r.LastCompletedOdometerKm, LastCompletedDateUtc = r.LastCompletedDateUtc,
        IsRecurring = r.IsRecurring, IsEnabled = r.IsEnabled, IsCompleted = r.IsCompleted,
        SnoozeCount = r.SnoozeCount, EstimatedCost = r.EstimatedCost,
        AlertLeadKm = r.AlertLeadKm, AlertLeadDays = r.AlertLeadDays, Notes = r.Notes,
        CreatedAtUtc = r.CreatedAtUtc
    };
}

[Table("trips")]
public sealed class TripEntryRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string Category { get; set; } = "Personal";
    public string StartPlace { get; set; } = string.Empty;
    public string EndPlace { get; set; } = string.Empty;
    [Indexed] public DateTime StartedAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    public double? StartOdometerKm { get; set; }
    public double? EndOdometerKm { get; set; }
    public double DistanceKm { get; set; }
    public double? EstimatedFuelCost { get; set; }
    public bool IsPassenger { get; set; }
    public string Tags { get; set; } = string.Empty;
    public double TotalSeconds { get; set; }
    public double MovingSeconds { get; set; }
    public double IdleSeconds { get; set; }
    public double ParkedOffSeconds { get; set; }
    public double AvgSpeedKmh { get; set; }
    public double CruisingSpeedKmh { get; set; }
    public double MaxSpeedKmh { get; set; }
    public double ElevationGainM { get; set; }
    public double ElevationLossM { get; set; }
    public int HardBrakes { get; set; }
    public int HardAccels { get; set; }
    public int StopCount { get; set; }
    public int LegCount { get; set; } = 1;
    public double LastLegDistanceKm { get; set; }
    public int FluidityScore { get; set; }
    public double? StartLat { get; set; }
    public double? StartLon { get; set; }
    public double? EndLat { get; set; }
    public double? EndLon { get; set; }
    public bool RecordedViaGps { get; set; }
    public string Source { get; set; } = "Manual";
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }

    public TripEntry ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, Category = Category,
        StartPlace = StartPlace, EndPlace = EndPlace,
        StartedAtUtc = VehicleRow.AsUtc(StartedAtUtc),
        EndedAtUtc = VehicleRow.AsUtc(EndedAtUtc),
        StartOdometerKm = StartOdometerKm, EndOdometerKm = EndOdometerKm,
        DistanceKm = DistanceKm, EstimatedFuelCost = EstimatedFuelCost,
        IsPassenger = IsPassenger, Tags = Tags,
        TotalSeconds = TotalSeconds, MovingSeconds = MovingSeconds, IdleSeconds = IdleSeconds, ParkedOffSeconds = ParkedOffSeconds,
        AvgSpeedKmh = AvgSpeedKmh, CruisingSpeedKmh = CruisingSpeedKmh, MaxSpeedKmh = MaxSpeedKmh,
        ElevationGainM = ElevationGainM, ElevationLossM = ElevationLossM,
        HardBrakes = HardBrakes, HardAccels = HardAccels, StopCount = StopCount,
        LegCount = LegCount > 0 ? LegCount : 1, LastLegDistanceKm = LastLegDistanceKm,
        FluidityScore = FluidityScore,
        StartLat = StartLat, StartLon = StartLon, EndLat = EndLat, EndLon = EndLon,
        RecordedViaGps = RecordedViaGps, Source = string.IsNullOrWhiteSpace(Source) ? "Manual" : Source,
        Notes = Notes, CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc)
    };

    public static TripEntryRow FromDomain(TripEntry t) => new()
    {
        Id = t.Id, VehicleId = t.VehicleId, Category = t.Category,
        StartPlace = t.StartPlace, EndPlace = t.EndPlace,
        StartedAtUtc = t.StartedAtUtc, EndedAtUtc = t.EndedAtUtc,
        StartOdometerKm = t.StartOdometerKm, EndOdometerKm = t.EndOdometerKm,
        DistanceKm = t.DistanceKm, EstimatedFuelCost = t.EstimatedFuelCost,
        IsPassenger = t.IsPassenger, Tags = t.Tags,
        TotalSeconds = t.TotalSeconds, MovingSeconds = t.MovingSeconds, IdleSeconds = t.IdleSeconds, ParkedOffSeconds = t.ParkedOffSeconds,
        AvgSpeedKmh = t.AvgSpeedKmh, CruisingSpeedKmh = t.CruisingSpeedKmh, MaxSpeedKmh = t.MaxSpeedKmh,
        ElevationGainM = t.ElevationGainM, ElevationLossM = t.ElevationLossM,
        HardBrakes = t.HardBrakes, HardAccels = t.HardAccels, StopCount = t.StopCount,
        LegCount = t.LegCount > 0 ? t.LegCount : 1, LastLegDistanceKm = t.LastLegDistanceKm,
        FluidityScore = t.FluidityScore,
        StartLat = t.StartLat, StartLon = t.StartLon, EndLat = t.EndLat, EndLon = t.EndLon,
        RecordedViaGps = t.RecordedViaGps, Source = t.Source,
        Notes = t.Notes, CreatedAtUtc = t.CreatedAtUtc
    };
}

[Table("documents")]
public sealed class VehicleDocumentRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string DocType { get; set; } = "RC";
    public string Title { get; set; } = string.Empty;
    public string DocumentNumber { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public DateTime? ExpiryDateUtc { get; set; }
    public string LocalFilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }

    public VehicleDocument ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, DocType = DocType, Title = Title,
        DocumentNumber = DocumentNumber, Issuer = Issuer,
        ExpiryDateUtc = VehicleRow.AsUtc(ExpiryDateUtc),
        LocalFilePath = LocalFilePath, MimeType = MimeType, Notes = Notes,
        CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc)
    };

    public static VehicleDocumentRow FromDomain(VehicleDocument d) => new()
    {
        Id = d.Id, VehicleId = d.VehicleId, DocType = d.DocType, Title = d.Title,
        DocumentNumber = d.DocumentNumber, Issuer = d.Issuer,
        ExpiryDateUtc = d.ExpiryDateUtc, LocalFilePath = d.LocalFilePath,
        MimeType = d.MimeType, Notes = d.Notes, CreatedAtUtc = d.CreatedAtUtc
    };
}

[Table("vehicle_specs")]
public sealed class VehicleSpecsRow
{
    [PrimaryKey] public string VehicleId { get; set; } = string.Empty;
    public string EngineOilGrade { get; set; } = string.Empty;
    public string OilCapacity { get; set; } = string.Empty;
    public string CoolantSpec { get; set; } = string.Empty;
    public string BrakeFluidSpec { get; set; } = string.Empty;
    public string GearboxOilSpec { get; set; } = string.Empty;
    public string BatterySpec { get; set; } = string.Empty;
    public string TyreSize { get; set; } = string.Empty;
    public double? RecommendedFrontPsi { get; set; }
    public double? RecommendedRearPsi { get; set; }
    public double? RecommendedSparePsi { get; set; }
    public string WiperSizes { get; set; } = string.Empty;
    public string BulbTypes { get; set; } = string.Empty;
    public string ServiceAdvisorName { get; set; } = string.Empty;
    public string ServiceAdvisorPhone { get; set; } = string.Empty;
    public string RoadsideAssistancePhone { get; set; } = string.Empty;
    public string InsurancePolicyNumber { get; set; } = string.Empty;
    public string InsuranceHelpline { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; }

    public VehicleSpecs ToDomain() => new()
    {
        VehicleId = VehicleId, EngineOilGrade = EngineOilGrade, OilCapacity = OilCapacity,
        CoolantSpec = CoolantSpec, BrakeFluidSpec = BrakeFluidSpec, GearboxOilSpec = GearboxOilSpec,
        BatterySpec = BatterySpec, TyreSize = TyreSize,
        RecommendedFrontPsi = RecommendedFrontPsi, RecommendedRearPsi = RecommendedRearPsi,
        RecommendedSparePsi = RecommendedSparePsi, WiperSizes = WiperSizes, BulbTypes = BulbTypes,
        ServiceAdvisorName = ServiceAdvisorName, ServiceAdvisorPhone = ServiceAdvisorPhone,
        RoadsideAssistancePhone = RoadsideAssistancePhone, InsurancePolicyNumber = InsurancePolicyNumber,
        InsuranceHelpline = InsuranceHelpline, Notes = Notes, UpdatedAtUtc = VehicleRow.AsUtc(UpdatedAtUtc)
    };

    public static VehicleSpecsRow FromDomain(VehicleSpecs s) => new()
    {
        VehicleId = s.VehicleId, EngineOilGrade = s.EngineOilGrade, OilCapacity = s.OilCapacity,
        CoolantSpec = s.CoolantSpec, BrakeFluidSpec = s.BrakeFluidSpec, GearboxOilSpec = s.GearboxOilSpec,
        BatterySpec = s.BatterySpec, TyreSize = s.TyreSize,
        RecommendedFrontPsi = s.RecommendedFrontPsi, RecommendedRearPsi = s.RecommendedRearPsi,
        RecommendedSparePsi = s.RecommendedSparePsi, WiperSizes = s.WiperSizes, BulbTypes = s.BulbTypes,
        ServiceAdvisorName = s.ServiceAdvisorName, ServiceAdvisorPhone = s.ServiceAdvisorPhone,
        RoadsideAssistancePhone = s.RoadsideAssistancePhone, InsurancePolicyNumber = s.InsurancePolicyNumber,
        InsuranceHelpline = s.InsuranceHelpline, Notes = s.Notes, UpdatedAtUtc = s.UpdatedAtUtc
    };
}

[Table("tyre_logs")]
public sealed class TyreLogRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    [Indexed] public DateTime OccurredAtUtc { get; set; }
    public double? OdometerKm { get; set; }
    public string ActionType { get; set; } = "Pressure Check";
    public double? FrontLeftPsi { get; set; }
    public double? FrontRightPsi { get; set; }
    public double? RearLeftPsi { get; set; }
    public double? RearRightPsi { get; set; }
    public double? SparePsi { get; set; }
    public double? FrontLeftTreadMm { get; set; }
    public double? FrontRightTreadMm { get; set; }
    public double? RearLeftTreadMm { get; set; }
    public double? RearRightTreadMm { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }

    public TyreLog ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, OccurredAtUtc = VehicleRow.AsUtc(OccurredAtUtc),
        OdometerKm = OdometerKm, ActionType = ActionType,
        FrontLeftPsi = FrontLeftPsi, FrontRightPsi = FrontRightPsi,
        RearLeftPsi = RearLeftPsi, RearRightPsi = RearRightPsi, SparePsi = SparePsi,
        FrontLeftTreadMm = FrontLeftTreadMm, FrontRightTreadMm = FrontRightTreadMm,
        RearLeftTreadMm = RearLeftTreadMm, RearRightTreadMm = RearRightTreadMm,
        Notes = Notes, CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc)
    };

    public static TyreLogRow FromDomain(TyreLog t) => new()
    {
        Id = t.Id, VehicleId = t.VehicleId, OccurredAtUtc = t.OccurredAtUtc,
        OdometerKm = t.OdometerKm, ActionType = t.ActionType,
        FrontLeftPsi = t.FrontLeftPsi, FrontRightPsi = t.FrontRightPsi,
        RearLeftPsi = t.RearLeftPsi, RearRightPsi = t.RearRightPsi, SparePsi = t.SparePsi,
        FrontLeftTreadMm = t.FrontLeftTreadMm, FrontRightTreadMm = t.FrontRightTreadMm,
        RearLeftTreadMm = t.RearLeftTreadMm, RearRightTreadMm = t.RearRightTreadMm,
        Notes = t.Notes, CreatedAtUtc = t.CreatedAtUtc
    };
}

[Table("planner_tasks")]
public sealed class PlannerTaskRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int Status { get; set; }
    public int Priority { get; set; } = 1;
    public int TargetGroup { get; set; }
    public double? EstimatedCost { get; set; }
    public DateTime? TargetDateUtc { get; set; }
    public double? TargetOdometerKm { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public PlannerTask ToDomain() => new()
    {
        Id = Id, VehicleId = VehicleId, Title = Title,
        Status = (PlannerStatus)Status, Priority = (PlannerPriority)Priority,
        TargetGroup = (ExpenseGroup)TargetGroup, EstimatedCost = EstimatedCost,
        TargetDateUtc = VehicleRow.AsUtc(TargetDateUtc), TargetOdometerKm = TargetOdometerKm,
        Notes = Notes, CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc),
        CompletedAtUtc = VehicleRow.AsUtc(CompletedAtUtc)
    };

    public static PlannerTaskRow FromDomain(PlannerTask t) => new()
    {
        Id = t.Id, VehicleId = t.VehicleId, Title = t.Title,
        Status = (int)t.Status, Priority = (int)t.Priority,
        TargetGroup = (int)t.TargetGroup, EstimatedCost = t.EstimatedCost,
        TargetDateUtc = t.TargetDateUtc, TargetOdometerKm = t.TargetOdometerKm,
        Notes = t.Notes, CreatedAtUtc = t.CreatedAtUtc, CompletedAtUtc = t.CompletedAtUtc
    };
}

[Table("checklists")]
public sealed class ChecklistRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = "✓";
    public string ItemsJson { get; set; } = "[]";
    public DateTime? LastCompletedAtUtc { get; set; }
    public double? LastCompletedOdometerKm { get; set; }
    public int CompletedCount { get; set; }
    public bool IsBuiltIn { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    public Checklist ToDomain()
    {
        List<ChecklistItem> items;
        try
        {
            items = System.Text.Json.JsonSerializer.Deserialize<List<ChecklistItem>>(ItemsJson) ?? [];
        }
        catch
        {
            items = [];
        }

        return new Checklist
        {
            Id = Id, VehicleId = VehicleId, Title = Title, Subtitle = Subtitle,
            IconGlyph = IconGlyph, Items = items,
            LastCompletedAtUtc = VehicleRow.AsUtc(LastCompletedAtUtc),
            LastCompletedOdometerKm = LastCompletedOdometerKm,
            CompletedCount = CompletedCount, IsBuiltIn = IsBuiltIn,
            CreatedAtUtc = VehicleRow.AsUtc(CreatedAtUtc)
        };
    }

    public static ChecklistRow FromDomain(Checklist c) => new()
    {
        Id = c.Id, VehicleId = c.VehicleId, Title = c.Title, Subtitle = c.Subtitle,
        IconGlyph = c.IconGlyph,
        ItemsJson = System.Text.Json.JsonSerializer.Serialize(c.Items ?? []),
        LastCompletedAtUtc = c.LastCompletedAtUtc,
        LastCompletedOdometerKm = c.LastCompletedOdometerKm,
        CompletedCount = c.CompletedCount, IsBuiltIn = c.IsBuiltIn,
        CreatedAtUtc = c.CreatedAtUtc
    };
}

[Table("trip_tracks")]
public sealed class TripTrackRow
{
    [PrimaryKey] public string TripId { get; set; } = string.Empty;
    [Indexed] public string VehicleId { get; set; } = string.Empty;
    public string PointsJson { get; set; } = "[]";
}

[Table("privacy_zones")]
public sealed class PrivacyZoneRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double RadiusMeters { get; set; } = 300;

    public PrivacyZone ToDomain() => new() { Id = Id, Name = Name, Lat = Lat, Lon = Lon, RadiusMeters = RadiusMeters };
    public static PrivacyZoneRow FromDomain(PrivacyZone z) => new() { Id = z.Id, Name = z.Name, Lat = z.Lat, Lon = z.Lon, RadiusMeters = z.RadiusMeters };
}

[Table("saved_places")]
public sealed class SavedPlaceRow
{
    [PrimaryKey] public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double RadiusMeters { get; set; } = 150;

    public SavedPlace ToDomain() => new() { Id = Id, Name = Name, Lat = Lat, Lon = Lon, RadiusMeters = RadiusMeters };
    public static SavedPlaceRow FromDomain(SavedPlace p) => new() { Id = p.Id, Name = p.Name, Lat = p.Lat, Lon = p.Lon, RadiusMeters = p.RadiusMeters };
}

[Table("parked_locations")]
public sealed class ParkedLocationRow
{
    [PrimaryKey] public string VehicleId { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lon { get; set; }
    public DateTime ParkedAtUtc { get; set; }
    public string TripId { get; set; } = string.Empty;
    public string PlaceLabel { get; set; } = string.Empty;

    public ParkedLocation ToDomain() => new()
    {
        VehicleId = VehicleId, Lat = Lat, Lon = Lon,
        ParkedAtUtc = VehicleRow.AsUtc(ParkedAtUtc),
        TripId = TripId, PlaceLabel = PlaceLabel
    };

    public static ParkedLocationRow FromDomain(ParkedLocation p) => new()
    {
        VehicleId = p.VehicleId, Lat = p.Lat, Lon = p.Lon,
        ParkedAtUtc = p.ParkedAtUtc, TripId = p.TripId, PlaceLabel = p.PlaceLabel
    };
}
