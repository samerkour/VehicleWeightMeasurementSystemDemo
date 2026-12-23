using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

/// <summary>
/// Read-only HTTP endpoints used for the initial page load and as a fallback
/// when a browser cannot establish a SignalR connection.
/// </summary>
[ApiController]
[Route("api/vehicles")]
public sealed class VehiclesApiController : ControllerBase
{
    private const int MaxCount = MonitoringOptions.MaxDashboardRows;

    private readonly VehicleMonitorCache _cache;
    private readonly IVehicleImageService _vehicleImages;

    public VehiclesApiController(
        VehicleMonitorCache cache,
        IVehicleImageService vehicleImages)
    {
        _cache = cache;
        _vehicleImages = vehicleImages;
    }

    [HttpGet("latest")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public ActionResult<IReadOnlyList<VehicleMonitorRow>> Latest([FromQuery] int? count = null)
    {
        IReadOnlyList<VehicleMonitorRow> rows = _cache.GetSnapshot();

        if (count is > 0)
        {
            rows = rows.Take(Math.Min(count.Value, MaxCount)).ToList();
        }

        return Ok(rows);
    }

    [HttpGet("status")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public ActionResult<MonitorStatus> Status() => Ok(_cache.GetStatus());

    [HttpGet("{vehicleId:int}/image")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Image(int vehicleId, CancellationToken cancellationToken)
    {
        var result = await _vehicleImages.GetLatestImageAsync(vehicleId, cancellationToken);

        Response.Headers.CacheControl = "private, no-store, no-cache, must-revalidate";

        return result.Status switch
        {
            VehicleImageStatus.Found => File(
                result.Content!,
                result.ContentType!,
                enableRangeProcessing: true),
            VehicleImageStatus.NoImage => NotFound(new
            {
                code = "image_not_found",
                message = "تصویری برای این خودرو ثبت نشده است."
            }),
            VehicleImageStatus.DatabaseError => StatusCode(
                StatusCodes.Status500InternalServerError,
                new
                {
                    code = "image_database_error",
                    message = "خطا در دریافت تصویر خودرو."
                }),
            _ => NotFound(new
            {
                code = "image_unavailable",
                message = "فایل تصویر این خودرو در دسترس نیست."
            })
        };
    }
}
