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
    IReadOnlyList<VehicleAxleRow> Axles);
