using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;

namespace VehicleWeightMeasurementSystemDemo.Domain.Services;

public sealed class VehicleViolationAssessment
{
    public int VehicleClass { get; init; }
    public double MaxAllowedWeightForClass { get; init; }
    public int MaxAllowedSpeedForClass { get; init; }
    public double TotalOverWeight { get; init; }
    public bool SpeedViolation { get; init; }
    public bool WeightViolation { get; init; }
    public IReadOnlyList<long> CrimeCodes { get; init; } = Array.Empty<long>();
    public bool IsCompliant => !SpeedViolation && !WeightViolation;
}

public interface IVehicleComplianceService
{
    double GetMaxAllowedWeightForClass(int vehicleClass);
    int GetMaxAllowedSpeedForClass(int vehicleClass);
    VehicleViolationAssessment Assess(int? vehicleClass, double? speedKmh, double? totalWeightKg);
    void UpdateSettings(VehicleClassificationSettings settings);
}

public sealed class VehicleComplianceService : IVehicleComplianceService
{
    private VehicleClassificationSettings _settings;

    public VehicleComplianceService(VehicleClassificationSettings settings) =>
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    public void UpdateSettings(VehicleClassificationSettings settings) =>
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    public double GetMaxAllowedWeightForClass(int vehicleClass) =>
        _settings.MaxAllowedWeightByClass.TryGetValue(vehicleClass, out var value)
            ? value
            : _settings.Thresholds.WeightViolationThresholdKg;

    public int GetMaxAllowedSpeedForClass(int vehicleClass) =>
        vehicleClass is >= 1 and <= 3
            ? _settings.Speed.LightVehicleThresholdKmh
            : _settings.Speed.HeavyVehicleThresholdKmh;

    public VehicleViolationAssessment Assess(int? vehicleClass, double? speedKmh, double? totalWeightKg)
    {
        // Unclassified records remain unclassified and must not receive guessed violations.
        if (vehicleClass is null or < 1 or > 14)
            return new VehicleViolationAssessment
            {
                VehicleClass = 0,
                MaxAllowedWeightForClass = _settings.Thresholds.WeightViolationThresholdKg,
                MaxAllowedSpeedForClass = 0
            };

        var cls = vehicleClass.Value;
        var speed = speedKmh ?? 0;
        var weight = totalWeightKg ?? 0;
        var maxWeight = GetMaxAllowedWeightForClass(cls);
        var maxSpeed = GetMaxAllowedSpeedForClass(cls);
        var overWeight = Math.Max(0, weight - maxWeight);
        var speedViolation = speed > maxSpeed;
        // Heavy classes (4..14, including buses) use a strict 110% threshold.
        var weightViolation = cls >= 4
            ? (decimal)weight > (decimal)maxWeight * 1.10m
            : weight > maxWeight;

        var crimes = new List<long>(2);
        if (speedViolation)
        {
            if (_settings.CrimeCodes.SpeedViolation <= 0)
                throw new InvalidOperationException("VehicleClassification:CrimeCodes:SpeedViolation must be positive.");
            crimes.Add(_settings.CrimeCodes.SpeedViolation);
        }
        if (weightViolation)
        {
            if (_settings.CrimeCodes.WeightViolation <= 0)
                throw new InvalidOperationException("VehicleClassification:CrimeCodes:WeightViolation must be positive.");
            crimes.Add(_settings.CrimeCodes.WeightViolation);
        }

        return new VehicleViolationAssessment
        {
            VehicleClass = cls,
            MaxAllowedWeightForClass = maxWeight,
            MaxAllowedSpeedForClass = maxSpeed,
            TotalOverWeight = overWeight,
            SpeedViolation = speedViolation,
            WeightViolation = weightViolation,
            CrimeCodes = crimes
        };
    }

    public static string? FormatCrimeCodes(IReadOnlyList<long> crimeCodes) =>
        crimeCodes is null || crimeCodes.Count == 0 ? null : string.Join(",", crimeCodes);
}
