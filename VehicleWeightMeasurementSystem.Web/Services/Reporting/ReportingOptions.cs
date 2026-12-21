namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>
/// Reporting configuration. DB timestamps are stored as local wall-clock time,
/// so TimeZone identifies the zone used for "today" and date/time displays.
/// </summary>
public sealed class ReportingOptions
{
    public string TimeZone { get; set; } = "Asia/Tehran";

    public int[] AllowedPageSizes { get; set; } = { 25, 50, 100 };

    public int DefaultPageSize { get; set; } = 25;

    public int MaxExportRows { get; set; } = 250_000;

    /// <summary>
    /// SQL command timeout for report queries. Reports scan/aggregate more rows
    /// than the live dashboard and need a larger allowance on slow storage.
    /// </summary>
    public int CommandTimeoutSeconds { get; set; } = 180;

    public IReadOnlyList<int> GetNormalizedPageSizes()
    {
        var sizes = (AllowedPageSizes ?? Array.Empty<int>())
            .Where(size => size > 0)
            .Distinct()
            .OrderBy(size => size)
            .ToArray();

        return sizes.Length > 0 ? sizes : new[] { 25, 50, 100 };
    }

    public int GetNormalizedDefaultPageSize()
    {
        var sizes = GetNormalizedPageSizes();
        return sizes.Contains(DefaultPageSize) ? DefaultPageSize : sizes[0];
    }
}
