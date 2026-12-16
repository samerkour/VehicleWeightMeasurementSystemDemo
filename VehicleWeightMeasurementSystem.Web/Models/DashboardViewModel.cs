using VehicleWeightMeasurementSystem.Web.Camera;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Models;

public sealed class DashboardViewModel
{
    public IReadOnlyList<VehicleMonitorRow> Rows { get; init; } = Array.Empty<VehicleMonitorRow>();

    public MonitorStatus Status { get; init; } = new();

    public CameraStatus Camera { get; init; } = new();

    public ViolationCodeOptions ViolationCodes { get; init; } = new();
}
