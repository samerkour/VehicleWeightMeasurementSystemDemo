using System.Text.Json.Serialization;

namespace VehicleWeightMeasurementSystem.Web.Models;

/// <summary>
/// One vehicle row as shown in the dashboard. It combines dbo.Vehicles,
/// dbo.Lines and aggregated dbo.Axles data. Violation flags are read from the
/// existing Vehicles.CrimeCodes value; they are never recalculated here.
/// </summary>
public sealed class VehicleMonitorRow
{
    public int Id { get; init; }

    public DateTime Timestamp { get; init; }

    public string? PlateNumber { get; init; }

    public int? VehicleClass { get; init; }

    public int? LineId { get; init; }

    public string? LineCode { get; init; }

    public string? LineName { get; init; }

    public double? Speed { get; init; }

    public double? AverageSpeed { get; init; }

    public double? GrossWeight { get; init; }

    public double? StandardWeight { get; init; }

    public double TotalOverWeight { get; init; }

    public int AxleCount { get; init; }

    public int OverweightAxleCount { get; init; }

    public double? MaxAxleWeight { get; init; }

    public string? CrimeCodes { get; init; }

    public bool SpeedViolation { get; init; }

    public bool WeightViolation { get; init; }

    /// <summary>One of: both, speed, weight, none.</summary>
    public string ViolationStatus { get; init; } = "none";

    public double? PlateConfidence { get; init; }

    public bool? Allowed { get; init; }

    public bool? WrongDirection { get; init; }

    /// <summary>
    /// Server-side change detector. It is never sent to browsers.
    /// </summary>
    [JsonIgnore]
    public string Fingerprint { get; set; } = string.Empty;
}
