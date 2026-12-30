namespace VehicleWeightMeasurementSystem.Web.Models;

public enum VehicleAxleQueryStatus
{
    Found,
    InvalidVehicleId,
    VehicleNotFound,
    DatabaseError
}

public sealed class VehicleAxleRow
{
    public int AxleIndex { get; init; }

    public double Weight { get; init; }

    public double? TimeMs { get; init; }

    public double? Distance { get; init; }

    public double? LengthToNext { get; init; }

    public bool? IsOverweight { get; init; }
}

public sealed record VehicleAxleResult(
    VehicleAxleQueryStatus Status,
    int VehicleId,
    string? PlateNumber,
    int? ExpectedAxleCount,
    bool IsIncomplete,
    IReadOnlyList<VehicleAxleRow> Axles)
{
    /// <summary>dbo.Vehicles.MaxAllowedWeightForClass.</summary>
    public double? MaxAllowedWeightForClass { get; init; }

    /// <summary>dbo.Vehicles.TotalWeight.</summary>
    public double? TotalWeight { get; init; }

    /// <summary>dbo.Vehicles.TotalOverWeight.</summary>
    public double? TotalOverWeight { get; init; }

    /// <summary>
    /// dbo.Vehicles.TotalWeight, exposed as GrossWeight with the same meaning
    /// and database source as the dashboard/report GrossWeight column.
    /// </summary>
    public double? GrossWeight { get; init; }
}
