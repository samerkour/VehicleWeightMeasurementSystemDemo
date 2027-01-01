using System.Globalization;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;
using VehicleWeightMeasurementSystemDemo.Domain.Entities;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;

namespace VehicleWeightMeasurementSystemDemo.Domain.Services;

public static class VehicleClassifier
{
    /// <summary>
    /// Pure, deterministic classification from the three vehicle parameters only:
    /// axle count, ordered consecutive axle distances in meters, and total weight
    /// in kilograms. Candidate classes are filtered by axle configuration and then
    /// by the configured maximum allowed weight for each class.
    /// </summary>
    public static VehicleClassificationResult ClassifyVehicle(
        int axleCount,
        IReadOnlyList<decimal> axleDistances,
        decimal totalWeight,
        VehicleClassificationSettings? settings) =>
        ClassifyVehicle(axleCount, axleDistances, totalWeight, settings?.MaxAllowedWeightByClass);

    /// <summary>
    /// Pure classification overload accepting the configured maximum allowed weight
    /// map directly. The map is required; no weight thresholds are hardcoded here.
    /// </summary>
    public static VehicleClassificationResult ClassifyVehicle(
        int axleCount,
        IReadOnlyList<decimal> axleDistances,
        decimal totalWeight,
        IReadOnlyDictionary<int, double>? maxAllowedWeightByClass)
    {
        if (axleCount < VehicleClassificationRules.MinimumAxleCount ||
            axleCount > VehicleClassificationRules.MaximumAxleCount)
        {
            return VehicleClassificationResult.UnsupportedAxleCount(
                $"Axle count must be between {VehicleClassificationRules.MinimumAxleCount} and " +
                $"{VehicleClassificationRules.MaximumAxleCount} (actual: {axleCount}).");
        }

        if (totalWeight <= 0)
        {
            return VehicleClassificationResult.InvalidInput(
                "Total weight must be a valid positive value in kilograms within the supported numeric range.",
                totalWeightValidated: false);
        }

        if (axleDistances is null)
        {
            return VehicleClassificationResult.MissingAxleDistance(
                "Axle distances are missing.",
                totalWeight);
        }

        var requiredDistanceCount = axleCount - 1;
        if (axleDistances.Count < requiredDistanceCount)
        {
            return VehicleClassificationResult.MissingAxleDistance(
                $"Missing axle distances: {requiredDistanceCount} required for {axleCount} axles, " +
                $"but {axleDistances.Count} supplied.",
                totalWeight);
        }

        if (axleDistances.Count > requiredDistanceCount)
        {
            return VehicleClassificationResult.InvalidInput(
                $"Axle distance count {axleDistances.Count} does not match {requiredDistanceCount} " +
                $"consecutive distances required for {axleCount} axles.",
                totalWeightValidated: true,
                totalWeight);
        }

        for (var i = 0; i < axleDistances.Count; i++)
        {
            var distance = axleDistances[i];
            if (distance <= 0)
            {
                return VehicleClassificationResult.InvalidInput(
                    $"Axle distance {i + 1}-{i + 2} must be a valid positive value (actual: {distance}).",
                    totalWeightValidated: true,
                    totalWeight);
            }
        }

        if (!TryReadConfiguredMaxWeights(
                maxAllowedWeightByClass,
                out var configuredMaxWeights,
                out var configurationError))
        {
            return VehicleClassificationResult.MissingWeightConfiguration(
                configurationError!,
                totalWeight,
                totalWeightValidated: true);
        }

        var axleMatches = new List<VehicleClassificationRule>();
        foreach (var rule in VehicleClassificationRules.All)
        {
            if (rule.AxleCount != axleCount)
                continue;

            if (Matches(rule, axleDistances))
                axleMatches.Add(rule);
        }

        if (axleMatches.Count == 0)
        {
            return VehicleClassificationResult.Unclassified(
                $"No vehicle class matches axle count {axleCount} and ordered axle distances " +
                $"[{string.Join(", ", axleDistances.Select(FormatDistance))}] m.",
                totalWeight);
        }

        var eligibleMatches = new List<VehicleClassificationRule>(axleMatches.Count);
        foreach (var match in axleMatches)
        {
            if (totalWeight <= configuredMaxWeights[match.VehicleClass])
                eligibleMatches.Add(match);
        }

        if (eligibleMatches.Count == 0)
        {
            var matchedClasses = string.Join(", ", axleMatches.Select(m => m.VehicleClass));
            return VehicleClassificationResult.WeightLimitExceeded(
                $"Total weight {FormatWeight(totalWeight)} kg exceeds the configured maximum allowed weight " +
                $"for every axle-distance matching class ({matchedClasses}).",
                totalWeight);
        }

        if (eligibleMatches.Count > 1)
        {
            var candidateClasses = eligibleMatches.Select(m => m.VehicleClass).ToArray();
            return VehicleClassificationResult.Ambiguous(
                $"Ambiguous classification: multiple vehicle classes match axle count {axleCount}, " +
                $"distances [{string.Join(", ", axleDistances.Select(FormatDistance))}] m, and total weight " +
                $"{FormatWeight(totalWeight)} kg within their configured maximum allowed weights " +
                $"(classes {string.Join(", ", candidateClasses)}).",
                candidateClasses,
                totalWeight);
        }

        var selected = eligibleMatches[0];
        return VehicleClassificationResult.Success(
            selected.VehicleClass,
            selected.VehicleType,
            totalWeight,
            configuredMaxWeights[selected.VehicleClass]);
    }

    /// <summary>
    /// Compatibility overload without weight configuration. Input is validated, then
    /// the missing configuration is reported explicitly; no class is guessed.
    /// </summary>
    public static VehicleClassificationResult ClassifyVehicle(
        int axleCount,
        IReadOnlyList<decimal> axleDistances,
        decimal totalWeight) =>
        ClassifyVehicle(axleCount, axleDistances, totalWeight, (IReadOnlyDictionary<int, double>?)null);

    /// <summary>
    /// Classifies an in-memory capture DTO. Axle records are ordered by
    /// <see cref="AxleDto.AxleIndex"/>; <see cref="AxleDto.Distance"/> values are
    /// treated as cumulative distance positions in meters, so consecutive
    /// axle distances are the differences between adjacent ordered positions.
    /// </summary>
    public static VehicleClassificationResult ClassifyVehicle(
        VehicleDto vehicle,
        VehicleClassificationSettings? settings,
        double? effectiveWeightKg = null)
    {
        if (vehicle is null)
            return VehicleClassificationResult.InvalidInput("Vehicle is missing.", totalWeightValidated: false);

        if (vehicle.AxleCount is null)
            return VehicleClassificationResult.InvalidInput(
                "Vehicle axle count is missing.",
                totalWeightValidated: false);

        var axleCount = vehicle.AxleCount.Value;
        if (axleCount < VehicleClassificationRules.MinimumAxleCount ||
            axleCount > VehicleClassificationRules.MaximumAxleCount)
        {
            return VehicleClassificationResult.UnsupportedAxleCount(
                $"Axle count must be between {VehicleClassificationRules.MinimumAxleCount} and " +
                $"{VehicleClassificationRules.MaximumAxleCount} (actual: {axleCount}).");
        }

        if (!TryConvertWeight(effectiveWeightKg ?? vehicle.TotalWeight, out var totalWeight))
        {
            return VehicleClassificationResult.InvalidInput(
                "Total weight must be a valid positive value in kilograms within the supported numeric range.",
                totalWeightValidated: false);
        }

        if (vehicle.Axles is null)
            return VehicleClassificationResult.MissingAxleDistance("Axle records are missing.", totalWeight);

        var records = new List<(int AxleIndex, double? Distance)>(vehicle.Axles.Count);
        foreach (var axle in vehicle.Axles)
        {
            if (axle is null)
                return VehicleClassificationResult.InvalidInput(
                    "Invalid null axle record.",
                    totalWeightValidated: true,
                    totalWeight);
            records.Add((axle.AxleIndex, axle.Distance));
        }

        if (!TryBuildConsecutiveDistances(records, axleCount, totalWeight, out var distances, out var failure))
            return failure!;

        return ClassifyVehicle(axleCount, distances, totalWeight, settings);
    }

    /// <summary>
    /// Compatibility overload without weight configuration.
    /// </summary>
    public static VehicleClassificationResult ClassifyVehicle(VehicleDto vehicle) =>
        ClassifyVehicle(vehicle, settings: null);

    /// <summary>
    /// Classifies persisted-style vehicle and axle records without performing a
    /// database query. Rows may arrive in any order; ordering is by AxleIndex.
    /// Missing (NULL) distances are reported as MissingAxleDistance and are never
    /// converted to zero or guessed.
    /// </summary>
    public static VehicleClassificationResult ClassifyStoredVehicle(
        VehicleEntity vehicle,
        IEnumerable<AxleEntity>? axles,
        VehicleClassificationSettings? settings) =>
        ClassifyStoredVehicle(vehicle, axles, settings?.MaxAllowedWeightByClass);

    /// <summary>
    /// Stored-record overload accepting the configured maximum allowed weight map.
    /// </summary>
    public static VehicleClassificationResult ClassifyStoredVehicle(
        VehicleEntity vehicle,
        IEnumerable<AxleEntity>? axles,
        IReadOnlyDictionary<int, double>? maxAllowedWeightByClass)
    {
        if (vehicle is null)
            return VehicleClassificationResult.InvalidInput("Vehicle is missing.", totalWeightValidated: false);

        if (vehicle.AxleCount is null)
            return VehicleClassificationResult.InvalidInput(
                "Vehicle axle count is missing.",
                totalWeightValidated: false);

        var axleCount = vehicle.AxleCount.Value;
        if (axleCount < VehicleClassificationRules.MinimumAxleCount ||
            axleCount > VehicleClassificationRules.MaximumAxleCount)
        {
            return VehicleClassificationResult.UnsupportedAxleCount(
                $"Axle count must be between {VehicleClassificationRules.MinimumAxleCount} and " +
                $"{VehicleClassificationRules.MaximumAxleCount} (actual: {axleCount}).");
        }

        if (!TryConvertWeight(vehicle.TotalWeight, out var totalWeight))
        {
            return VehicleClassificationResult.InvalidInput(
                "Total weight must be a valid positive value in kilograms within the supported numeric range.",
                totalWeightValidated: false);
        }

        if (axles is null)
            return VehicleClassificationResult.MissingAxleDistance("Axle records are missing.", totalWeight);

        var records = new List<(int AxleIndex, double? Distance)>();
        foreach (var axle in axles)
        {
            if (axle is null)
                return VehicleClassificationResult.InvalidInput(
                    "Invalid null axle record.",
                    totalWeightValidated: true,
                    totalWeight);
            records.Add((axle.AxleIndex, axle.Distance));
        }

        if (!TryBuildConsecutiveDistances(records, axleCount, totalWeight, out var distances, out var failure))
            return failure!;

        return ClassifyVehicle(axleCount, distances, totalWeight, maxAllowedWeightByClass);
    }

    /// <summary>
    /// Compatibility stored-record overload without weight configuration.
    /// </summary>
    public static VehicleClassificationResult ClassifyStoredVehicle(
        VehicleEntity vehicle,
        IEnumerable<AxleEntity>? axles) =>
        ClassifyStoredVehicle(vehicle, axles, (IReadOnlyDictionary<int, double>?)null);

    /// <summary>
    /// Compatibility wrapper used by the evaluation/compliance workflow. Returns
    /// null when classification fails, is ambiguous, or is not uniquely eligible.
    /// </summary>
    public static int? Classify(
        VehicleDto vehicle,
        VehicleClassificationSettings settings,
        double? effectiveWeightKg = null)
    {
        if (settings is null) return null;
        return ClassifyVehicle(vehicle, settings, effectiveWeightKg).VehicleClass;
    }

    private static bool Matches(VehicleClassificationRule rule, IReadOnlyList<decimal> distances)
    {
        if (rule.DistanceRanges.Count != distances.Count)
            return false;

        for (var i = 0; i < distances.Count; i++)
        {
            if (!rule.DistanceRanges[i].Contains(distances[i]))
                return false;
        }

        return true;
    }

    private static bool TryReadConfiguredMaxWeights(
        IReadOnlyDictionary<int, double>? source,
        out Dictionary<int, decimal> configuredMaxWeights,
        out string? error)
    {
        configuredMaxWeights = new Dictionary<int, decimal>();
        error = null;

        if (source is null)
        {
            error = "Maximum allowed weight configuration (MaxAllowedWeightByClass) is missing.";
            return false;
        }

        var missingClasses = new List<int>();
        var invalidClasses = new List<int>();
        foreach (var rule in VehicleClassificationRules.All)
        {
            var classId = rule.VehicleClass;
            if (!source.TryGetValue(classId, out var rawMaxWeight))
            {
                missingClasses.Add(classId);
                continue;
            }

            if (!TryConvertConfiguredWeight(rawMaxWeight, out var maxWeight))
            {
                invalidClasses.Add(classId);
                continue;
            }

            configuredMaxWeights[classId] = maxWeight;
        }

        if (missingClasses.Count == 0 && invalidClasses.Count == 0)
            return true;

        var parts = new List<string>();
        if (missingClasses.Count > 0)
            parts.Add("missing configured maximum allowed weight for class(es): " +
                      string.Join(", ", missingClasses));
        if (invalidClasses.Count > 0)
            parts.Add("invalid configured maximum allowed weight for class(es): " +
                      string.Join(", ", invalidClasses));

        error = "Maximum allowed weight configuration (MaxAllowedWeightByClass) is incomplete or invalid: " +
                string.Join("; ", parts) + ".";
        return false;
    }

    private static bool TryConvertConfiguredWeight(double rawWeight, out decimal weight)
    {
        weight = 0;
        if (double.IsNaN(rawWeight) ||
            double.IsInfinity(rawWeight) ||
            rawWeight <= 0)
        {
            return false;
        }

        try
        {
            weight = (decimal)rawWeight;
        }
        catch (OverflowException)
        {
            return false;
        }

        return weight > 0;
    }

    private static bool TryConvertWeight(double? rawWeight, out decimal weight)
    {
        weight = 0;
        if (!rawWeight.HasValue ||
            double.IsNaN(rawWeight.Value) ||
            double.IsInfinity(rawWeight.Value))
        {
            return false;
        }

        try
        {
            weight = (decimal)rawWeight.Value;
        }
        catch (OverflowException)
        {
            return false;
        }

        return weight > 0;
    }

    private static bool TryBuildConsecutiveDistances(
        IReadOnlyList<(int AxleIndex, double? Distance)> records,
        int axleCount,
        decimal totalWeight,
        out List<decimal> distances,
        out VehicleClassificationResult? failure)
    {
        distances = new List<decimal>(axleCount - 1);
        failure = null;

        var byIndex = new SortedDictionary<int, decimal>();
        foreach (var record in records)
        {
            if (record.AxleIndex <= 0)
            {
                failure = VehicleClassificationResult.InvalidInput(
                    $"Invalid axle index {record.AxleIndex}.",
                    totalWeightValidated: true,
                    totalWeight);
                return false;
            }

            // The WIM parser always emits six axle slots; slots above the
            // vehicle's declared axle count are unrelated trailing records.
            if (record.AxleIndex > axleCount)
                continue;

            if (byIndex.ContainsKey(record.AxleIndex))
            {
                failure = VehicleClassificationResult.InvalidInput(
                    $"Duplicate axle record for AxleIndex {record.AxleIndex}.",
                    totalWeightValidated: true,
                    totalWeight);
                return false;
            }

            if (!record.Distance.HasValue)
            {
                failure = VehicleClassificationResult.MissingAxleDistance(
                    $"Missing axle distance for AxleIndex {record.AxleIndex}.",
                    totalWeight);
                return false;
            }

            if (!TryConvertCumulativeDistance(record.Distance.Value, out var position))
            {
                failure = VehicleClassificationResult.InvalidInput(
                    $"Invalid distance for AxleIndex {record.AxleIndex}.",
                    totalWeightValidated: true,
                    totalWeight);
                return false;
            }

            byIndex[record.AxleIndex] = position;
        }

        for (var index = 1; index <= axleCount; index++)
        {
            if (!byIndex.ContainsKey(index))
            {
                failure = VehicleClassificationResult.MissingAxleDistance(
                    $"Missing axle record or distance for AxleIndex {index}.",
                    totalWeight);
                return false;
            }
        }

        decimal? previous = null;
        for (var index = 1; index <= axleCount; index++)
        {
            var current = byIndex[index];
            if (previous.HasValue)
            {
                var consecutive = current - previous.Value;
                if (consecutive <= 0)
                {
                    failure = VehicleClassificationResult.InvalidInput(
                        $"Distance between axles {index - 1} and {index} must be positive " +
                        $"(cumulative positions are not strictly increasing).",
                        totalWeightValidated: true,
                        totalWeight);
                    return false;
                }

                distances.Add(consecutive);
            }

            previous = current;
        }

        return true;
    }

    private static bool TryConvertCumulativeDistance(double rawDistance, out decimal distance)
    {
        distance = 0;
        if (double.IsNaN(rawDistance) ||
            double.IsInfinity(rawDistance) ||
            rawDistance < 0)
        {
            return false;
        }

        try
        {
            // Stored DTO/entity distances are doubles; normalize binary floating
            // noise to a stable decimal representation before boundary checks.
            var converted = (decimal)rawDistance;
            distance = decimal.Round(converted, 4, MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            return false;
        }

        return distance >= 0;
    }

    private static string FormatDistance(decimal distance) =>
        distance.ToString("0.####", CultureInfo.InvariantCulture);

    private static string FormatWeight(decimal weight) =>
        weight.ToString("0.####", CultureInfo.InvariantCulture);

    public static double? ComputeVehicleLength(VehicleDto vehicle)
    {
        if (vehicle?.Axles == null || vehicle.Axles.Count == 0) return null;
        var distances = vehicle.Axles.Where(a => a.Distance.HasValue).Select(a => a.Distance!.Value).ToList();
        return distances.Count == 0 ? null : Math.Round(distances.Max(), 2);
    }
}
