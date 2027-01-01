namespace VehicleWeightMeasurementSystemDemo.Domain.Services;

/// <summary>Explicit outcome category of the deterministic vehicle classifier.</summary>
public enum VehicleClassificationStatus
{
    Success,
    Ambiguous,
    Unclassified,
    InvalidInput,
    MissingAxleDistance,
    UnsupportedAxleCount,
    WeightLimitExceeded,
    MissingWeightConfiguration
}

/// <summary>
/// Result of the deterministic axle-count / axle-distance / total-weight classifier.
/// When more than one class remains eligible after applying the configured
/// maximum weight for each candidate, the result is explicitly ambiguous and no
/// class is selected.
/// </summary>
public sealed class VehicleClassificationResult
{
    public VehicleClassificationStatus Status { get; init; }
    public int? VehicleClass { get; init; }
    public string? VehicleType { get; init; }
    public bool IsSuccessful => Status == VehicleClassificationStatus.Success;
    public bool IsAmbiguous => Status == VehicleClassificationStatus.Ambiguous;
    public string? FailureReason { get; init; }

    /// <summary>Classes remaining after axle configuration and weight eligibility filtering.</summary>
    public IReadOnlyList<int> CandidateClasses { get; init; } = Array.Empty<int>();

    /// <summary>Total vehicle weight in kilograms used for classification.</summary>
    public decimal? TotalWeight { get; init; }

    /// <summary>
    /// Configured maximum allowed weight of the uniquely selected class in
    /// kilograms. Null when no unique class was selected or no unique maximum applies.
    /// </summary>
    public decimal? MaximumAllowedWeight { get; init; }

    /// <summary>True when the supplied total weight was a valid positive value.</summary>
    public bool TotalWeightValidated { get; init; }

    public static VehicleClassificationResult Success(
        int vehicleClass,
        string vehicleType,
        decimal totalWeight,
        decimal maximumAllowedWeight) =>
        new()
        {
            Status = VehicleClassificationStatus.Success,
            VehicleClass = vehicleClass,
            VehicleType = vehicleType,
            CandidateClasses = new[] { vehicleClass },
            TotalWeight = totalWeight,
            MaximumAllowedWeight = maximumAllowedWeight,
            TotalWeightValidated = true
        };

    public static VehicleClassificationResult Ambiguous(
        string reason,
        IReadOnlyList<int> candidateClasses,
        decimal totalWeight) =>
        new()
        {
            Status = VehicleClassificationStatus.Ambiguous,
            FailureReason = reason,
            CandidateClasses = candidateClasses,
            TotalWeight = totalWeight,
            TotalWeightValidated = true
        };

    public static VehicleClassificationResult Unclassified(string reason, decimal totalWeight) =>
        new()
        {
            Status = VehicleClassificationStatus.Unclassified,
            FailureReason = reason,
            TotalWeight = totalWeight,
            TotalWeightValidated = true
        };

    public static VehicleClassificationResult InvalidInput(
        string reason,
        bool totalWeightValidated,
        decimal? totalWeight = null) =>
        new()
        {
            Status = VehicleClassificationStatus.InvalidInput,
            FailureReason = reason,
            TotalWeight = totalWeight,
            TotalWeightValidated = totalWeightValidated
        };

    public static VehicleClassificationResult MissingAxleDistance(
        string reason,
        decimal? totalWeight = null,
        bool totalWeightValidated = true) =>
        new()
        {
            Status = VehicleClassificationStatus.MissingAxleDistance,
            FailureReason = reason,
            TotalWeight = totalWeight,
            TotalWeightValidated = totalWeightValidated
        };

    public static VehicleClassificationResult UnsupportedAxleCount(string reason) =>
        new()
        {
            Status = VehicleClassificationStatus.UnsupportedAxleCount,
            FailureReason = reason,
            TotalWeightValidated = false
        };

    public static VehicleClassificationResult WeightLimitExceeded(string reason, decimal totalWeight) =>
        new()
        {
            Status = VehicleClassificationStatus.WeightLimitExceeded,
            FailureReason = reason,
            TotalWeight = totalWeight,
            TotalWeightValidated = true
        };

    public static VehicleClassificationResult MissingWeightConfiguration(
        string reason,
        decimal? totalWeight = null,
        bool totalWeightValidated = true) =>
        new()
        {
            Status = VehicleClassificationStatus.MissingWeightConfiguration,
            FailureReason = reason,
            TotalWeight = totalWeight,
            TotalWeightValidated = totalWeightValidated
        };
}
