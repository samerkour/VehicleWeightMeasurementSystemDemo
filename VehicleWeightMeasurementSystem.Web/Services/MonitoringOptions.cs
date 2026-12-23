namespace VehicleWeightMeasurementSystem.Web.Services;

/// <summary>
/// Polling loop configuration. The poll interval is five seconds; each cycle
/// reads only the newest IDs and a small recent window.
/// </summary>
public sealed class MonitoringOptions
{
    /// <summary>Hard upper bound for rows rendered on the Home dashboard.</summary>
    public const int MaxDashboardRows = 200;

    public int PollIntervalMs { get; set; } = 5000;

    /// <summary>How many of the newest rows are kept/rendered on the dashboard.</summary>
    public int SnapshotSize { get; set; } = 200;

    /// <summary>
    /// How many of the newest existing vehicles are re-read on every cycle to
    /// detect updates (Vehicles has no updated-at/rowversion column).
    /// </summary>
    public int RecentWindowSize { get; set; } = 60;

    /// <summary>Upper bound for brand-new rows fetched in one cycle.</summary>
    public int MaxNewRowsPerCycle { get; set; } = 200;

    /// <summary>In-memory fingerprint cache size used for update detection.</summary>
    public int CacheCapacity { get; set; } = 1500;

    public int CommandTimeoutSeconds { get; set; } = 60;
}
