using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Camera;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

[Route("camera")]
public sealed class CameraController : Controller
{
    private static readonly Regex SafeFileName =
        new(@"^[A-Za-z0-9_.-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly HikvisionStreamService _stream;

    public CameraController(HikvisionStreamService stream)
    {
        _stream = stream;
    }

    /// <summary>Returns camera state without credentials.</summary>
    [HttpGet("status")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public ActionResult<CameraStatus> Status() => Ok(_stream.GetStatus());

    /// <summary>Restarts the FFmpeg session; no credentials are accepted or returned.</summary>
    [HttpPost("reconnect")]
    [ValidateAntiForgeryToken]
    public ActionResult<CameraStatus> Reconnect()
    {
        _stream.RequestReconnect();
        return Ok(_stream.GetStatus());
    }

    /// <summary>
    /// Serves the live HLS playlist and MPEG-TS segments. Only files inside the
    /// configured HLS directory with a safe name and .m3u8/.ts extension can be
    /// read, which prevents path traversal.
    /// </summary>
    [HttpGet("hls/{name}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Hls(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !SafeFileName.IsMatch(name))
        {
            return BadRequest();
        }

        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (extension is not (".m3u8" or ".ts"))
        {
            return NotFound();
        }

        var directory = _stream.GetHlsDirectory();
        var directoryPrefix = directory.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        var fullPath = Path.GetFullPath(Path.Combine(directory, name));
        if (!fullPath.StartsWith(directoryPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return NotFound();
        }

        if (!System.IO.File.Exists(fullPath))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Content-Type-Options"] = "nosniff";

        var contentType = extension == ".m3u8"
            ? "application/vnd.apple.mpegurl"
            : "video/mp2t";

        // FFmpeg is writing these files; allow shared read/write/delete access.
        var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            options: FileOptions.Asynchronous | FileOptions.SequentialScan);

        return File(stream, contentType, enableRangeProcessing: false);
    }
}
