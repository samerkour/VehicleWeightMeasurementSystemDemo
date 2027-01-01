namespace VehicleWeightMeasurementSystemDemo.Domain.Services;

/// <summary>Inclusive axle-to-axle distance range in meters.</summary>
public readonly record struct AxleDistanceRange(decimal MinimumMeters, decimal MaximumMeters)
{
    public bool Contains(decimal distanceMeters) =>
        distanceMeters >= MinimumMeters && distanceMeters <= MaximumMeters;
}

/// <summary>One reference-table classification rule.</summary>
public sealed record VehicleClassificationRule(
    int VehicleClass,
    string VehicleType,
    int AxleCount,
    IReadOnlyList<AxleDistanceRange> DistanceRanges);

/// <summary>
/// Central 14-class vehicle classification reference table. Each rule's ranges
/// are ordered: element 0 is axle 1-2, element 1 is axle 2-3, and so on.
/// </summary>
public static class VehicleClassificationRules
{
    public const int MinimumAxleCount = 2;
    public const int MaximumAxleCount = 6;

    private static AxleDistanceRange Range(decimal min, decimal max) => new(min, max);

    public static IReadOnlyList<VehicleClassificationRule> All { get; } = new VehicleClassificationRule[]
    {
        new(1, "Passenger Car", 2, new[] { Range(2.3m, 3.2m) }),
        new(2, "Pickup", 2, new[] { Range(2.5m, 3.8m) }),
        new(3, "Light Truck", 2, new[] { Range(3.0m, 4.5m) }),
        new(4, "Heavy Truck (2 Axles)", 2, new[] { Range(3.5m, 6.0m) }),
        new(5, "Bus (2 Axles)", 2, new[] { Range(5.0m, 7.5m) }),

        new(6, "Bus (3 Axles)", 3, new[] { Range(5.0m, 7.0m), Range(1.2m, 2.0m) }),
        new(7, "Truck (3 Axles)", 3, new[] { Range(3.5m, 5.5m), Range(1.2m, 1.8m) }),
        new(8, "Semi-Trailer (3 Axles)", 3, new[] { Range(3.5m, 5.0m), Range(5.0m, 9.0m) }),

        new(9, "Truck (4 Axles)", 4, new[] { Range(3.0m, 5.5m), Range(1.2m, 2.0m), Range(1.2m, 2.0m) }),
        new(10, "Semi-Trailer (4 Axles, 12 Wheels)", 4, new[] { Range(3.0m, 4.5m), Range(5.0m, 9.0m), Range(1.2m, 2.0m) }),
        new(11, "Semi-Trailer (4 Axles, 14 Wheels)", 4, new[] { Range(3.0m, 4.5m), Range(5.0m, 9.0m), Range(1.2m, 2.0m) }),

        new(12, "Semi-Trailer (5 Axles, 12 Wheels)", 5, new[] { Range(3.0m, 4.5m), Range(5.0m, 9.0m), Range(1.2m, 2.0m), Range(1.2m, 2.0m) }),
        new(13, "Semi-Trailer (5 Axles, 18 Wheels)", 5, new[] { Range(3.0m, 4.5m), Range(5.0m, 9.0m), Range(1.2m, 2.0m), Range(1.2m, 2.0m) }),

        new(14, "Semi-Trailer (6 Axles)", 6, new[] { Range(3.0m, 4.5m), Range(1.2m, 2.0m), Range(5.0m, 9.0m), Range(1.2m, 2.0m), Range(1.2m, 2.0m) })
    };
}
