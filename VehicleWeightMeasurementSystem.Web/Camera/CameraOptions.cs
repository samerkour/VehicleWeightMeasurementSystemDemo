namespace VehicleWeightMeasurementSystem.Web.Camera;

/// <summary>
/// Hikvision RTSP settings. The password is never written to source control;
/// supply it through Camera:Password in user secrets (Development) or the
/// Camera__Password environment variable (Production).
/// </summary>
public sealed class CameraOptions
{
    public bool Enabled { get; set; } = true;

    public string Host { get; set; } = "192.168.1.64";

    public int RtspPort { get; set; } = 554;

    public string UserName { get; set; } = "Admin";

    /// <summary>Secret. Intentionally empty in the committed configuration.</summary>
    public string? Password { get; set; }

    /// <summary>"main" or "sub". The substream is the default for a dashboard.</summary>
    public string PreferredStream { get; set; } = "sub";

    public string MainStreamPath { get; set; } = "/Streaming/Channels/101";

    public string SubStreamPath { get; set; } = "/Streaming/Channels/102";

    public string RtspTransport { get; set; } = "tcp";

    public string FfmpegPath { get; set; } = "ffmpeg";

    public bool Transcode { get; set; } = true;

    public string VideoBitrate { get; set; } = "1200k";

    public string MaxVideoBitrate { get; set; } = "1500k";

    public string VideoBufferSize { get; set; } = "3000k";

    public string HlsDirectory { get; set; } = "App_Data/hls";

    public int HlsSegmentSeconds { get; set; } = 1;

    public int HlsListSize { get; set; } = 6;

    public int StartupTimeoutSeconds { get; set; } = 15;

    public int StaleStreamSeconds { get; set; } = 12;

    public int ReconnectDelaySeconds { get; set; } = 5;

    public int MaxReconnectDelaySeconds { get; set; } = 30;
}
