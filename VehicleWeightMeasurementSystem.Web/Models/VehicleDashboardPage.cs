namespace VehicleWeightMeasurementSystem.Web.Models;

/// <summary>
/// One server-paginated page of current-day dashboard rows. TotalCount is the
/// count after the current search/filter is applied; DayTotalCount is always
/// the unfiltered total for the current calendar day.
/// </summary>
public sealed class VehicleDashboardPage
{
    public IReadOnlyList<VehicleMonitorRow> Items { get; init; } = Array.Empty<VehicleMonitorRow>();

    public int TotalCount { get; init; }

    public int DayTotalCount { get; init; }

    public int DaySpeedViolationCount { get; init; }

    public int DayWeightViolationCount { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    public int TotalPages { get; init; }

    public string Sort { get; init; } = "timestamp";

    public string SortDir { get; init; } = "desc";
}
