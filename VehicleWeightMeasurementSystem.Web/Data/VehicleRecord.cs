namespace VehicleWeightMeasurementSystem.Web.Data;

/// <summary>
/// Read-only projection of dbo.Vehicles. Only the columns used by the
/// monitoring dashboard are mapped; the application never writes to this table.
/// </summary>
public sealed class VehicleRecord
{
    public int Id { get; set; }

    public DateTime Timestamp { get; set; }

    public string? PlateNumber { get; set; }

    public double? Speed { get; set; }

    public double? AverageSpeed { get; set; }

    public int? AxleCount { get; set; }

    public double? TotalWeight { get; set; }

    public int? LineId { get; set; }

    public double? PlateConfidence { get; set; }

    public int? PlateReadStatus { get; set; }

    public bool? Allowed { get; set; }

    public bool? WrongDirection { get; set; }

    public int? VehicleClass { get; set; }

    public double? Longitude { get; set; }

    public double? Latitude { get; set; }

    public double? VehicleLen { get; set; }

    public double TotalOverWeight { get; set; }

    public int? SpeedType { get; set; }

    public string? CrimeCodes { get; set; }

    public int MaxAllowedSpeedForClass { get; set; }

    public double MaxAllowedWeightForClass { get; set; }
}
