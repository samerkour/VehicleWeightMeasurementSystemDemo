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
    private const int MaxCount = 1000;

    private readonly VehicleMonitorCache _cache;

    public VehiclesApiController(VehicleMonitorCache cache)
    {
        _cache = cache;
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
}
