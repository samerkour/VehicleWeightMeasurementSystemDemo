namespace VehicleWeightMeasurementSystem.Web.Data;

/// <summary>
/// Read-only projection of dbo.Lines. Vehicles.LineId references Lines.Id.
/// </summary>
public sealed class LineRecord
{
    public int Id { get; set; }

    public string LineCode { get; set; } = string.Empty;

    public string LineName { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}
