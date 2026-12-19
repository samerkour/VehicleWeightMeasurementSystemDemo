using Microsoft.Extensions.Options;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>
/// Provides the configured reporting timezone. The database stores local
/// wall-clock timestamps without offsets, so filter boundaries are compared
/// directly to those wall-clock values rather than being converted to UTC.
/// The timezone is used for "today" and report generation timestamps.
/// </summary>
public sealed class ReportingClock
{
    public ReportingClock(IOptions<ReportingOptions> options)
    {
        var configured = options.Value.TimeZone;
        TimeZoneId = string.IsNullOrWhiteSpace(configured) ? "Asia/Tehran" : configured.Trim();
        TimeZone = ResolveTimeZone(TimeZoneId);

        var offset = TimeZone.GetUtcOffset(DateTime.UtcNow);
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var absolute = offset.Duration();
        TimeZoneLabel = $"{TimeZoneId} (UTC{sign}{absolute.Hours:00}:{absolute.Minutes:00})";
    }

    public string TimeZoneId { get; }

    public TimeZoneInfo TimeZone { get; }

    public string TimeZoneLabel { get; }

    /// <summary>Current wall-clock time in the configured reporting timezone.</summary>
    public DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZone);

    private static TimeZoneInfo ResolveTimeZone(string id)
    {
        if (TryFind(id, out var zone))
        {
            return zone;
        }

        if (!string.Equals(id, "Asia/Tehran", StringComparison.OrdinalIgnoreCase) &&
            TryFind("Asia/Tehran", out zone))
        {
            return zone;
        }

        if (!string.Equals(id, "Iran Standard Time", StringComparison.OrdinalIgnoreCase) &&
            TryFind("Iran Standard Time", out zone))
        {
            return zone;
        }

        try
        {
            return TimeZoneInfo.CreateCustomTimeZone(
                "Asia/Tehran",
                new TimeSpan(3, 30, 0),
                "Iran Standard Time",
                "Iran Standard Time");
        }
        catch (ArgumentException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static bool TryFind(string id, out TimeZoneInfo zone)
    {
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            zone = null!;
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            zone = null!;
            return false;
        }
    }
}
