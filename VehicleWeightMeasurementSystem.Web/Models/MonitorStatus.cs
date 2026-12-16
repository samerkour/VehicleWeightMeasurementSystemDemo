namespace VehicleWeightMeasurementSystem.Web.Models;

/// <summary>
/// Live health information for the polling loop. All timestamps are UTC and
/// are formatted by the browser in the local time zone.
/// </summary>
public sealed record MonitorStatus
{
    public bool DatabaseOnline { get; init; }

    public string? DatabaseError { get; init; }

    public DateTimeOffset? LastPollAt { get; init; }

    public DateTimeOffset? LastSuccessAt { get; init; }

    public DateTimeOffset? LastVehicleAt { get; init; }

    public int PollIntervalMs { get; init; } = 1000;

    public int VehicleCount { get; init; }

    public long? LastMaxId { get; init; }

    /// <summary>One of: starting, online, offline.</summary>
    public string State { get; init; } = "starting";
}
