using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

/// <summary>
/// Read-only JSON endpoint for the Home dashboard. The rolling last-24-hour
/// filter, search, sorting, counting and pagination all run in SQL Server.
/// </summary>
[ApiController]
[Route("api/dashboard")]
public sealed class DashboardApiController : ControllerBase
{
    private readonly IVehicleDashboardQuery _query;
    private readonly ILogger<DashboardApiController> _logger;

    public DashboardApiController(
        IVehicleDashboardQuery query,
        ILogger<DashboardApiController> logger)
    {
        _query = query;
        _logger = logger;
    }

    [HttpGet("vehicles")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Vehicles(
        [FromQuery] VehicleDashboardQueryRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var page = await _query.GetCurrentDayPageAsync(
                request ?? new VehicleDashboardQueryRequest(),
                cancellationToken);
            return Ok(page);
        }
        catch (VehicleDashboardValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Dashboard last-24-hours page query failed.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = "ارتباط با پایگاه داده برقرار نشد؛ لطفاً دوباره تلاش کنید." });
        }
    }
}
