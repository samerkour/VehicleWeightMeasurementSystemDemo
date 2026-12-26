namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

/// <summary>
/// One row in the Vehicle Reports grid. Weight names follow the actual
/// database columns: GrossWeight = TotalWeight, AllowedWeight =
/// MaxAllowedWeightForClass and OverWeight = TotalOverWeight.
/// </summary>
public sealed class VehicleReportRow
{
    public int Id { get; set; }

    public DateTime Timestamp { get; set; }

    public string TimestampJalali { get; set; } = string.Empty;

    public string? PlateNumber { get; set; }

    public string PlateDisplay { get; set; } = string.Empty;

    public string? LineName { get; set; }

    public string? LineCode { get; set; }

    public double? Speed { get; set; }

    /// <summary>Authoritative permitted speed from dbo.Vehicles.MaxAllowedSpeedForClass.</summary>
    public int? SpeedLimit { get; set; }

    public double? AverageSpeed { get; set; }

    public double? GrossWeight { get; set; }

    public double? AllowedWeight { get; set; }

    public double OverWeight { get; set; }

    public int? AxleCount { get; set; }

    public int? VehicleClass { get; set; }

    public string? CrimeCodes { get; set; }

    public bool SpeedViolation { get; set; }

    public bool WeightViolation { get; set; }

    /// <summary>One of: both, speed, weight, none.</summary>
    public string ViolationStatus { get; set; } = "none";

    public double? PlateConfidence { get; set; }
}
