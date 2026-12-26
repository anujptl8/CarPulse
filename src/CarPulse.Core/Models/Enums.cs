namespace CarPulse.Core.Models;

public enum VehicleType
{
    Car = 0,
    Motorcycle = 1,
    SuvTruck = 2,
    Van = 3
}

public enum FuelType
{
    Petrol = 0,
    Diesel = 1,
    Cng = 2,
    Lpg = 3,
    E20 = 4,
    Electric = 5
}

public enum DistanceUnit
{
    Kilometers = 0,
    Miles = 1
}

public enum VolumeUnit
{
    Liters = 0,
    UsGallons = 1,
    UkGallons = 2
}

public enum EfficiencyUnit
{
    KmPerLiter = 0,
    LitersPer100Km = 1,
    MpgUs = 2,
    MpgUk = 3
}

public enum ExpenseGroup
{
    Service = 0,
    Part = 1,
    Other = 2,
    Upgrade = 3
}

public enum DashboardPeriod
{
    ThisMonth = 0,
    Last3Months = 1,
    Last6Months = 2,
    ThisYear = 3,
    AllTime = 4
}

public enum ReminderStatus
{
    Ok = 0,
    DueSoon = 1,
    Overdue = 2
}

public enum AppThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2
}

public enum TimelineItemKind
{
    Fuel = 0,
    Service = 1,
    Part = 2,
    Other = 3,
    Upgrade = 4
}

public enum PlannerStatus
{
    ToDo = 0,
    InProgress = 1,
    Done = 2
}

public enum PlannerPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}
