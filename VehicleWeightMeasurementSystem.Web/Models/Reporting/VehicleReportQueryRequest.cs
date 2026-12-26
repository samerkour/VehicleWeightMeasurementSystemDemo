namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

/// <summary>
/// Raw query parameters accepted by the report API and Excel export endpoint.
/// Numeric and date values are kept as strings so Persian/Arabic digits,
/// separators and invalid input can be validated consistently server-side.
/// </summary>
public sealed class VehicleReportQueryRequest
{
    public string? FromDate { get; set; }

    public string? FromTime { get; set; }

    public string? ToDate { get; set; }

    public string? ToTime { get; set; }

    /// <summary>Optional alias for <see cref="FromDate"/>; may include an inline time.</summary>
    public string? From { get; set; }

    /// <summary>Optional alias for <see cref="ToDate"/>; may include an inline time.</summary>
    public string? To { get; set; }

    /// <summary>Legacy single-field plate query; new UI sends the four sections below.</summary>
    public string? Plate { get; set; }

    public string? Part1 { get; set; }

    public string? Letter { get; set; }

    public string? Part2 { get; set; }

    public string? Part3 { get; set; }

    public string? MinGrossWeight { get; set; }

    public string? MaxGrossWeight { get; set; }

    /// <summary>Allowed/standard weight (dbo.Vehicles.MaxAllowedWeightForClass).</summary>
    public string? MinAllowedWeight { get; set; }

    public string? MaxAllowedWeight { get; set; }

    /// <summary>Excess weight (dbo.Vehicles.TotalOverWeight).</summary>
    public string? MinOverWeight { get; set; }

    public string? MaxOverWeight { get; set; }

    public string? MinSpeed { get; set; }

    public string? MaxSpeed { get; set; }

    public string? CrimeCodes { get; set; }

    public string? ViolationStatus { get; set; }

    public string? MinAxleCount { get; set; }

    public string? MaxAxleCount { get; set; }

    public int? LineId { get; set; }

    public string? Sort { get; set; }

    public string? SortDir { get; set; }

    public int? Page { get; set; }

    public int? PageSize { get; set; }
}
