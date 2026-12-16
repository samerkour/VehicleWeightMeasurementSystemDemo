using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace VehicleWeightMeasurementSystem.Web.Camera;

/// <summary>
/// Converts the Hikvision RTSP stream to browser-friendly HLS with FFmpeg.
///
/// Security:
///  - credentials come only from configuration / environment variables;
///  - the RTSP URI is passed through ProcessStartInfo.ArgumentList (never a
///    shell), and is never logged or returned by the status endpoint;
///  - FFmpeg stderr is redacted before it is logged or stored.
///
/// Reliability:
///  - one FFmpeg process per session, supervised by a single background loop;
///  - automatic reconnect with capped exponential backoff;
///  - a stalled playlist triggers a reconnect;
///  - manual reconnect cancels the current session and wakes the retry delay.
/// </summary>
public sealed class HikvisionStreamService : BackgroundService
{
    private const string PlaylistFileName = "index.m3u8";

    private readonly IOptionsMonitor<CameraOptions> _optionsMonitor;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<HikvisionStreamService> _logger;

    private readonly object _gate = new();
    private readonly SemaphoreSlim _wake = new(0, 1);

    private Process? _process;
    private CancellationTokenSource? _sessionCts;
    private CameraStatus _status = new()
    {
        Enabled = true,
        State = "starting",
        Message = "در حال آماده‌سازی دوربین..."
    };

    private DateTime _lastPlaylistWriteUtc = DateTime.MinValue;
    private string? _hlsDirectory;
    private string? _ffmpegPath;
    private int _reconnectAttempts;

    public HikvisionStreamService(
        IOptionsMonitor<CameraOptions> optionsMonitor,
        IWebHostEnvironment environment,
        ILogger<HikvisionStreamService> logger)
    {
        _optionsMonitor = optionsMonitor;
        _environment = environment;
        _logger = logger;
    }

    public CameraStatus GetStatus()
    {
        lock (_gate)
        {
            return _status;
        }
    }

    /// <summary>Absolute directory that contains the live HLS playlist/segments.</summary>
    public string GetHlsDirectory()
    {
        var options = _optionsMonitor.CurrentValue;
        return Path.GetFullPath(Path.Combine(_environment.ContentRootPath, options.HlsDirectory));
    }

    /// <summary>Requests an immediate reconnect without exposing any credentials.</summary>
    public void RequestReconnect()
    {
        CancellationTokenSource? session;

        lock (_gate)
        {
            _status = _status with
            {
                State = "reconnecting",
                Message = "درخواست اتصال مجدد...",
                LastError = null,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            session = _sessionCts;
        }

        try
        {
            session?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The session finished between reading the field and cancelling.
        }

        try
        {
            if (_wake.CurrentCount == 0)
            {
                _wake.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // A wake-up is already pending.
        }

        _logger.LogInformation("Manual camera reconnect requested");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Hikvision camera streaming service started");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var options = _optionsMonitor.CurrentValue;

                SyncEnabled(options.Enabled);

                if (!options.Enabled)
                {
                    SetStatus("disabled", "دوربین در تنظیمات غیرفعال است", enabled: false);
                    await DelayAsync(TimeSpan.FromSeconds(10), stoppingToken);
                    continue;
                }

                if (_ffmpegPath is null || !File.Exists(_ffmpegPath))
                {
                    _ffmpegPath = ResolveFfmpeg(options);
                }

                if (_ffmpegPath is null)
                {
                    SetStatus(
                        "ffmpeg-missing",
                        "FFmpeg یافت نشد. FFmpeg را نصب کنید یا مسیر Camera:FfmpegPath را تنظیم کنید.");
                    await DelayAsync(TimeSpan.FromSeconds(15), stoppingToken);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(options.Password))
                {
                    SetStatus(
                        "no-credentials",
                        "رمز دوربین تنظیم نشده است. Camera:Password را از User Secrets یا متغیر محیطی Camera__Password مقداردهی کنید.");
                    await DelayAsync(TimeSpan.FromSeconds(10), stoppingToken);
                    continue;
                }

                try
                {
                    await RunSessionAsync(options, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    // Manual reconnect. Drop the backoff and reconnect promptly.
                    _reconnectAttempts = 0;
                }
                catch (Exception exception)
                {
                    var message = Sanitize(exception.Message);
                    _ffmpegPath = null;
                    SetStatus("error", "اتصال دوربین قطع شد", lastError: message);
                    _logger.LogWarning(exception, "Camera stream session failed: {Message}", message);
                }

                if (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                var baseDelay = Math.Max(1, options.ReconnectDelaySeconds);
                var maxDelay = Math.Max(baseDelay, options.MaxReconnectDelaySeconds);
                var delaySeconds = Math.Min(
                    maxDelay,
                    baseDelay * Math.Pow(2, Math.Min(4, _reconnectAttempts)));

                _reconnectAttempts++;
                SetStatus(
                    "reconnecting",
                    $"تلاش مجدد برای اتصال در {delaySeconds:0} ثانیه...",
                    reconnectAttempts: _reconnectAttempts);

                var sleptFullDelay = await DelayAsync(
                    TimeSpan.FromSeconds(delaySeconds),
                    stoppingToken);

                if (!sleptFullDelay)
                {
                    // Manual reconnect woke the delay early.
                    _reconnectAttempts = 0;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        finally
        {
            KillProcess(_process);
            _logger.LogInformation("Hikvision camera streaming service stopped");
        }
    }

    private async Task RunSessionAsync(CameraOptions options, CancellationToken stoppingToken)
    {
        _hlsDirectory = GetHlsDirectory();
        Directory.CreateDirectory(_hlsDirectory);
        CleanupHlsDirectory(_hlsDirectory);

        var rtspUrl = BuildRtspUri(options);
        var arguments = BuildFfmpegArguments(options, rtspUrl);
        var playlistPath = Path.Combine(_hlsDirectory, PlaylistFileName);

        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

        lock (_gate)
        {
            _sessionCts = sessionCts;
        }

        Process? process = null;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _ffmpegPath!,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = _hlsDirectory
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            var stderr = new Queue<string>();

            process = new Process
            {
                StartInfo = startInfo,
                EnableRaisingEvents = true
            };

            process.ErrorDataReceived += (_, eventArgs) =>
            {
                if (string.IsNullOrWhiteSpace(eventArgs.Data))
                {
                    return;
                }

                var line = Sanitize(eventArgs.Data);
                lock (stderr)
                {
                    stderr.Enqueue(line);
                    while (stderr.Count > 30)
                    {
                        stderr.Dequeue();
                    }
                }
            };

            process.OutputDataReceived += (_, _) => { };

            _logger.LogInformation(
                "Starting camera stream. PreferredStream={PreferredStream} Transcode={Transcode}",
                options.PreferredStream,
                options.Transcode);

            if (!process.Start())
            {
                throw new InvalidOperationException("FFmpeg could not be started.");
            }

            lock (_gate)
            {
                _process = process;
            }

            process.BeginErrorReadLine();
            process.BeginOutputReadLine();

            SetStatus(
                "connecting",
                "در حال اتصال به دوربین...",
                reconnectAttempts: _reconnectAttempts);

            var startupDeadline = DateTime.UtcNow.AddSeconds(Math.Max(3, options.StartupTimeoutSeconds));
            var started = false;

            while (DateTime.UtcNow < startupDeadline)
            {
                sessionCts.Token.ThrowIfCancellationRequested();

                if (process.HasExited)
                {
                    throw new InvalidOperationException(
                        $"FFmpeg exited with code {process.ExitCode}. {Tail(stderr)}");
                }

                var playlist = new FileInfo(playlistPath);
                if (playlist.Exists && playlist.Length > 0)
                {
                    started = true;
                    break;
                }

                await Task.Delay(200, sessionCts.Token);
            }

            if (!started)
            {
                throw new TimeoutException(
                    $"دوربین در {options.StartupTimeoutSeconds} ثانیه پاسخ نداد. {Tail(stderr)}");
            }

            _lastPlaylistWriteUtc = DateTime.UtcNow;
            _reconnectAttempts = 0;

            SetStatus(
                "streaming",
                "پخش زنده دوربین فعال است",
                streamingSince: DateTimeOffset.UtcNow,
                lastSegmentAt: DateTimeOffset.UtcNow,
                reconnectAttempts: 0);

            while (!sessionCts.Token.IsCancellationRequested)
            {
                await Task.Delay(1000, sessionCts.Token);

                if (process.HasExited)
                {
                    throw new InvalidOperationException(
                        $"FFmpeg stopped with code {process.ExitCode}. {Tail(stderr)}");
                }

                var playlist = new FileInfo(playlistPath);
                if (playlist.Exists && playlist.LastWriteTimeUtc > _lastPlaylistWriteUtc)
                {
                    _lastPlaylistWriteUtc = playlist.LastWriteTimeUtc;
                    SetStatus(
                        "streaming",
                        "پخش زنده دوربین فعال است",
                        lastSegmentAt: DateTimeOffset.UtcNow);
                }

                if ((DateTime.UtcNow - _lastPlaylistWriteUtc).TotalSeconds
                    > Math.Max(5, options.StaleStreamSeconds))
                {
                    throw new TimeoutException(
                        "جریان دوربین متوقف شده است؛ فایل پخش به‌روز نمی‌شود.");
                }
            }
        }
        catch (OperationCanceledException) when (
            sessionCts.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            SetStatus("reconnecting", "اتصال مجدد به دوربین...");
            throw;
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_sessionCts, sessionCts))
                {
                    _sessionCts = null;
                }
            }

            KillProcess(process);
        }
    }

    private static string BuildRtspUri(CameraOptions options)
    {
        var host = options.Host?.Trim();

        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Camera host is not configured.");
        }

        if (host.Contains("://", StringComparison.Ordinal))
        {
            host = new Uri(host).Host;
        }

        var userName = Uri.EscapeDataString(options.UserName ?? string.Empty);
        var password = Uri.EscapeDataString(options.Password ?? string.Empty);

        var path = string.Equals(options.PreferredStream, "main", StringComparison.OrdinalIgnoreCase)
            ? options.MainStreamPath
            : options.SubStreamPath;

        if (string.IsNullOrWhiteSpace(path))
        {
            path = "/Streaming/Channels/102";
        }

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        var port = options.RtspPort is > 0 and <= 65535 ? options.RtspPort : 554;

        return $"rtsp://{userName}:{password}@{host}:{port}{path}";
    }

    private List<string> BuildFfmpegArguments(CameraOptions options, string rtspUrl)
    {
        var arguments = new List<string>
        {
            "-nostdin",
            "-hide_banner",
            "-loglevel", "warning",
            "-rtsp_transport", string.IsNullOrWhiteSpace(options.RtspTransport) ? "tcp" : options.RtspTransport,
            // RTSP demuxer socket I/O timeout in microseconds. FFmpeg 7+ rejects
            // the old generic '-rw_timeout' for the RTSP demuxer.
            "-timeout", "5000000",
            "-i", rtspUrl,
            "-an"
        };

        if (options.Transcode)
        {
            arguments.AddRange(new[]
            {
                "-c:v", "libx264",
                "-preset", "ultrafast",
                "-tune", "zerolatency",
                "-profile:v", "baseline",
                "-pix_fmt", "yuv420p",
                "-g", "25",
                "-sc_threshold", "0",
                "-b:v", options.VideoBitrate,
                "-maxrate", options.MaxVideoBitrate,
                "-bufsize", options.VideoBufferSize
            });
        }
        else
        {
            arguments.AddRange(new[] { "-c:v", "copy" });
        }

        arguments.AddRange(new[]
        {
            "-f", "hls",
            "-hls_time", Math.Max(1, options.HlsSegmentSeconds).ToString(CultureInfo.InvariantCulture),
            "-hls_list_size", Math.Max(3, options.HlsListSize).ToString(CultureInfo.InvariantCulture),
            "-hls_flags", "delete_segments+omit_endlist",
            "-hls_allow_cache", "0",
            "-hls_segment_type", "mpegts",
            "-hls_segment_filename", Path.Combine(_hlsDirectory!, "seg_%05d.ts"),
            Path.Combine(_hlsDirectory!, PlaylistFileName)
        });

        return arguments;
    }

    private static string? ResolveFfmpeg(CameraOptions options)
    {
        var configured = options.FfmpegPath;

        if (!string.IsNullOrWhiteSpace(configured))
        {
            var expanded = Environment.ExpandEnvironmentVariables(configured.Trim().Trim('"'));

            if (Path.IsPathRooted(expanded)
                || expanded.Contains(Path.DirectorySeparatorChar)
                || expanded.Contains(Path.AltDirectorySeparatorChar))
            {
                if (File.Exists(expanded))
                {
                    return Path.GetFullPath(expanded);
                }
            }
            else
            {
                var onPath = FindOnPath(expanded);
                if (onPath is not null)
                {
                    return onPath;
                }
            }
        }

        return FindOnPath("ffmpeg") ?? CommonFfmpegPaths().FirstOrDefault(File.Exists);
    }

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var candidates = OperatingSystem.IsWindows()
                         && !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? new[] { fileName + ".exe", fileName }
            : new[] { fileName };

        foreach (var directory in path.Split(
                     Path.PathSeparator,
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var candidate in candidates)
            {
                try
                {
                    var fullPath = Path.Combine(directory, candidate);
                    if (File.Exists(fullPath))
                    {
                        return fullPath;
                    }
                }
                catch (ArgumentException)
                {
                    // Ignore malformed PATH entries.
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> CommonFfmpegPaths()
    {
        yield return @"C:\ffmpeg\bin\ffmpeg.exe";
        yield return @"C:\Program Files\ffmpeg\bin\ffmpeg.exe";
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Microsoft\WinGet\Links\ffmpeg.exe");
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"chocolatey\bin\ffmpeg.exe");
    }

    private void CleanupHlsDirectory(string directory)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var extension = Path.GetExtension(file);
                if (extension.Equals(".ts", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".m3u8", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Could not clean the HLS directory");
        }
    }

    private void KillProcess(Process? process)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_process, process))
            {
                _process = null;
            }
        }

        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                if (!process.WaitForExit(3000))
                {
                    _logger.LogWarning("FFmpeg did not stop within 3 seconds");
                }
            }
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Error while stopping FFmpeg");
        }
        finally
        {
            process.Dispose();
        }
    }

    private void SetStatus(
        string state,
        string message,
        bool? enabled = null,
        string? lastError = null,
        DateTimeOffset? streamingSince = null,
        DateTimeOffset? lastSegmentAt = null,
        int? reconnectAttempts = null)
    {
        CameraStatus previous;

        lock (_gate)
        {
            previous = _status;
            _status = _status with
            {
                Enabled = enabled ?? previous.Enabled,
                State = state,
                Message = message,
                LastError = lastError,
                StreamingSince = state == "streaming"
                    ? streamingSince ?? previous.StreamingSince
                    : null,
                LastSegmentAt = lastSegmentAt ?? previous.LastSegmentAt,
                ReconnectAttempts = reconnectAttempts ?? previous.ReconnectAttempts,
                UpdatedAt = DateTimeOffset.UtcNow
            };
        }

        if (!string.Equals(previous.State, state, StringComparison.Ordinal))
        {
            _logger.LogInformation(
                "Camera state changed: {PreviousState} -> {State}. {Message}",
                previous.State,
                state,
                message);
        }
    }

    private void SyncEnabled(bool enabled)
    {
        var changed = false;

        lock (_gate)
        {
            if (_status.Enabled != enabled)
            {
                _status = _status with
                {
                    Enabled = enabled,
                    UpdatedAt = DateTimeOffset.UtcNow
                };
                changed = true;
            }
        }

        if (changed)
        {
            _logger.LogInformation("Camera enabled state changed to {Enabled}", enabled);
        }
    }

    /// <summary>Returns true when the whole delay elapsed, false on a manual wake-up.</summary>
    private async Task<bool> DelayAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        var signaled = await _wake.WaitAsync(delay, stoppingToken);
        return !signaled;
    }

    private static string Tail(Queue<string> lines)
    {
        lock (lines)
        {
            return lines.Count == 0 ? string.Empty : string.Join(" | ", lines);
        }
    }

    private static string Sanitize(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return string.Empty;
        }

        var sanitized = Regex.Replace(
            message,
            @"rtsp://[^\s""']+",
            "rtsp://***",
            RegexOptions.IgnoreCase);

        sanitized = Regex.Replace(
            sanitized,
            @"//[^/\s:@]+:[^/\s@]+@",
            "//***:***@",
            RegexOptions.IgnoreCase);

        sanitized = sanitized.Replace("\r", " ").Replace("\n", " ").Trim();
        return sanitized.Length > 500 ? sanitized[..500] : sanitized;
    }
}
