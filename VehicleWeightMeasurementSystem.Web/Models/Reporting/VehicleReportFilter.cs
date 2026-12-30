namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

public enum ViolationStatusFilter
{
    All = 0,
    None = 1,
    Speed = 2,
    Weight = 3,
    Both = 4
}

/// <summary>
/// Validated, strongly typed report filters. DateTime bounds are Gregorian
/// local wall-clock values matching dbo.Vehicles.Timestamp.
/// </summary>
public sealed class VehicleReportFilter
{
    public DateTime? FromInclusive { get; init; }

    public DateTime? ToExclusive { get; init; }

    /// <summary>
    /// Inclusive upper bound used by rolling windows such as the Home dashboard's
    /// last 24 hours. Reports continue to use <see cref="ToExclusive"/>.
    /// </summary>
    public DateTime? ToInclusive { get; init; }

    public JalaliDateParts? FromDateJalali { get; init; }

    public JalaliDateParts? ToDateJalali { get; init; }

    public string? FromTimeText { get; init; }

    public string? ToTimeText { get; init; }

    public string? PlateRaw { get; init; }

    public IReadOnlyList<string> PlateSearchTokens { get; init; } = Array.Empty<string>();

    /// <summary>Normalized first two-digit plate section (stored leftmost pair).</summary>
    public string Part1 { get; init; } = string.Empty;

    /// <summary>Normalized single-letter plate section.</summary>
    public string Letter { get; init; } = string.Empty;

    /// <summary>Normalized three-digit middle plate section.</summary>
    public string Part2 { get; init; } = string.Empty;

    /// <summary>Normalized last two-digit plate section (stored rightmost pair).</summary>
    public string Part3 { get; init; } = string.Empty;

    public bool HasPlateSections =>
        Part1.Length > 0 ||
        Letter.Length > 0 ||
        Part2.Length > 0 ||
        Part3.Length > 0;

    public double? MinGrossWeight { get; init; }

    public double? MaxGrossWeight { get; init; }

    public double? MinAllowedWeight { get; init; }

    public double? MaxAllowedWeight { get; init; }

    public double? MinOverWeight { get; init; }

    public double? MaxOverWeight { get; init; }

    public double? MinSpeed { get; init; }

    public double? MaxSpeed { get; init; }

    public int? MinAxleCount { get; init; }

    public int? MaxAxleCount { get; init; }

    public IReadOnlyList<string> CrimeCodeTokens { get; init; } = Array.Empty<string>();

    public ViolationStatusFilter ViolationStatus { get; init; } = ViolationStatusFilter.All;

    public int? LineId { get; init; }

    public bool HasPlate => HasPlateSections || PlateSearchTokens.Count > 0;

    public bool HasAnyFilter =>
        FromInclusive.HasValue ||
        ToExclusive.HasValue ||
        ToInclusive.HasValue ||
        HasPlate ||
        MinGrossWeight.HasValue ||
        MaxGrossWeight.HasValue ||
        MinAllowedWeight.HasValue ||
        MaxAllowedWeight.HasValue ||
        MinOverWeight.HasValue ||
        MaxOverWeight.HasValue ||
        MinSpeed.HasValue ||
        MaxSpeed.HasValue ||
        MinAxleCount.HasValue ||
        MaxAxleCount.HasValue ||
        CrimeCodeTokens.Count > 0 ||
        ViolationStatus != ViolationStatusFilter.All ||
        LineId.HasValue;
}

public sealed class VehicleReportQueryParameters
{
    public VehicleReportFilter Filter { get; init; } = new();

    public string Sort { get; init; } = "timestamp";

    public bool Descending { get; init; } = true;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;
}
