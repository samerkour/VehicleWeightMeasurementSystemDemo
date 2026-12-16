namespace VehicleWeightMeasurementSystem.Web.Camera;

/// <summary>
/// Camera state exposed to the browser. It never contains the RTSP URL,
/// username or password.
/// </summary>
public sealed record CameraStatus
{
    public bool Enabled { get; init; }

    /// <summary>
    /// disabled, starting, ffmpeg-missing, no-credentials, connecting,
    /// streaming, reconnecting, error.
    /// </summary>
    public string State { get; init; } = "starting";

    public string Message { get; init; } = "در حال آماده‌سازی دوربین...";

    public string? LastError { get; init; }

    public DateTimeOffset? StreamingSince { get; init; }

    public DateTimeOffset? LastSegmentAt { get; init; }

    public int ReconnectAttempts { get; init; }

    public string StreamUrl { get; init; } = "/camera/hls/index.m3u8";

    public string PreferredStream { get; init; } = "sub";

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    public bool IsStreaming => State == "streaming";
}
