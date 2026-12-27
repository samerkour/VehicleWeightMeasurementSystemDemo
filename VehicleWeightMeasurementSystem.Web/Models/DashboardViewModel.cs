using VehicleWeightMeasurementSystem.Web.Camera;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Models;

public sealed class DashboardViewModel
{
    public IReadOnlyList<VehicleMonitorRow> Rows { get; init; } = Array.Empty<VehicleMonitorRow>();

    public int TotalCount { get; init; }

    public int DayTotalCount { get; init; }

    public int DaySpeedViolationCount { get; init; }

    public int DayWeightViolationCount { get; init; }

    public int PageNumber { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    public int TotalPages { get; init; }

    public string Sort { get; init; } = "timestamp";

    public string SortDir { get; init; } = "desc";

    public IReadOnlyList<int> AllowedPageSizes { get; init; } = Array.Empty<int>();

    public string? LoadWarning { get; init; }

    public MonitorStatus Status { get; init; } = new();

    public CameraStatus Camera { get; init; } = new();

    public ViolationCodeOptions ViolationCodes { get; init; } = new();
}
