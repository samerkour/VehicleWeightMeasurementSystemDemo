namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

public sealed class LineOption
{
    public int Id { get; init; }

    public string LineCode { get; init; } = string.Empty;

    public string LineName { get; init; } = string.Empty;

    public bool IsActive { get; init; }
}
