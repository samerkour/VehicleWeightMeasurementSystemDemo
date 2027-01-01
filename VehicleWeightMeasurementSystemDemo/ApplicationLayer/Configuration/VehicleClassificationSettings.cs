namespace VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;

/// <summary>Configuration contract for 14-class vehicle classification and compliance.</summary>
public sealed class VehicleClassificationSettings
{
    public ThresholdSettings Thresholds { get; set; } = new();
    public ClassificationOptions Settings { get; set; } = new();
    public SpeedSettings Speed { get; set; } = new();
    public CrimeCodeSettings CrimeCodes { get; set; } = new();
    public List<VehicleClassificationRule> Rules { get; set; } = new();
    public Dictionary<int, double> MaxAllowedWeightByClass { get; set; } = new();
}

public sealed class ThresholdSettings
{
    public double SedanMaxWeight { get; set; } = 1500;
    public double PickupMaxWeight { get; set; } = 3500;
    public double LightTruckMaxWeight { get; set; } = 6000;
    public double Truck3MaxWeight { get; set; } = 18000;
    public double Truck4MaxWeight { get; set; } = 24000;
    public double Truck5MaxWeight { get; set; } = 32000;
    public double Truck6MaxWeight { get; set; } = 40000;
    public double WeightViolationThresholdKg { get; set; } = 44000;
}

public sealed class ClassificationOptions
{
    public byte ExpectedDirection { get; set; } = 1;
    public float MinConfidence { get; set; } = 0.65f;
    public List<int> SupportedAxleCounts { get; set; } = new() { 1, 2, 3, 4, 5, 6 };
    public string FallbackMode { get; set; } = "Unclassified";
    public int FixedFallbackClass { get; set; } = 1;
}

public sealed class SpeedSettings
{
    public int SpeedTypeNone { get; set; }
    public int SpeedTypeInstant { get; set; } = 1;
    public int SpeedTypeAverage { get; set; } = 2;
    public int SpeedTypeInstantAndAverage { get; set; } = 3;
    public int HeavyVehicleThresholdKmh { get; set; } = 100;
    public int LightVehicleThresholdKmh { get; set; } = 110;
}

public sealed class CrimeCodeSettings
{
    public long SpeedViolation { get; set; } = 2056;
    public long WeightViolation { get; set; } = 2020;
}

/// <summary>One ordered, data-driven classification rule.</summary>
public sealed class VehicleClassificationRule
{
    public int Axles { get; set; }
    public string BodyType { get; set; } = string.Empty;
    public int? WheelCount { get; set; }
    public string? MaxWeight { get; set; }
    public string? MinWeightExclusive { get; set; }
    // The supplied JSON intentionally spells this property VehicleClasss.
    public int VehicleClasss { get; set; }
}
