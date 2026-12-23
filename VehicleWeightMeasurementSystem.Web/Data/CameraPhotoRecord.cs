namespace VehicleWeightMeasurementSystem.Web.Data;

/// <summary>
/// Read-only projection of dbo.CameraPhotos. Only the columns required to
/// locate a vehicle's latest image are selected; the dashboard never writes to
/// this table.
/// </summary>
public sealed class CameraPhotoRecord
{
    public long Id { get; set; }

    public int? VehicleId { get; set; }

    public string? FullPath { get; set; }

    public DateTime? CapturedAt { get; set; }

    public DateTime? ImportedAt { get; set; }
}
