namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

public sealed class VehicleReportPage
{
    public IReadOnlyList<VehicleReportRow> Items { get; init; } = Array.Empty<VehicleReportRow>();

    public int TotalCount { get; init; }

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalPages { get; init; }

    public string Sort { get; init; } = "timestamp";

    public string SortDir { get; init; } = "desc";
}
