namespace VehicleWeightMeasurementSystem.Web.Data;

/// <summary>
/// Read-only projection of dbo.Axles. Axles.VehicleId references Vehicles.Id.
/// </summary>
public sealed class AxleRecord
{
    public int Id { get; set; }

    public int VehicleId { get; set; }

    public int AxleIndex { get; set; }

    public double Weight { get; set; }

    public double? TimeMs { get; set; }

    public double? Distance { get; set; }

    public double? LengthToNext { get; set; }

    public bool? IsOverweight { get; set; }
}
