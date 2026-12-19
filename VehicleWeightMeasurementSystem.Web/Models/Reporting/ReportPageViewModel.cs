using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

public sealed class ReportPageViewModel
{
    public IReadOnlyList<LineOption> Lines { get; init; } = Array.Empty<LineOption>();

    public ViolationCodeOptions ViolationCodes { get; init; } = new();

    public IReadOnlyList<int> AllowedPageSizes { get; init; } = new[] { 25, 50, 100 };

    public int DefaultPageSize { get; init; } = 25;

    public string DefaultSort { get; init; } = "timestamp";

    public string DefaultSortDir { get; init; } = "desc";

    /// <summary>Today's Jalali date in Persian digits, using the configured reporting timezone.</summary>
    public string TodayJalali { get; init; } = string.Empty;

    public string TimeZoneLabel { get; init; } = string.Empty;

    public string? LoadWarning { get; init; }
}
