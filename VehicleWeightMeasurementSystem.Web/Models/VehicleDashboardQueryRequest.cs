namespace VehicleWeightMeasurementSystem.Web.Models;

/// <summary>
/// Query parameters accepted by the Home dashboard current-day endpoint.
/// The date range is never accepted from the browser; it is always calculated
/// server-side from the configured reporting timezone.
/// </summary>
public sealed class VehicleDashboardQueryRequest
{
    public string? Plate { get; set; }

    public string? Part1 { get; set; }

    public string? Letter { get; set; }

    public string? Part2 { get; set; }

    public string? Part3 { get; set; }

    public string? ViolationStatus { get; set; }

    public string? Sort { get; set; }

    public string? SortDir { get; set; }

    public int? Page { get; set; }

    public int? PageSize { get; set; }
}
