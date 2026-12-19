using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

/// <summary>
/// Read-only JSON endpoint backing the Vehicle Reports grid. Filtering,
/// sorting and pagination are all executed by SQL Server.
/// </summary>
[ApiController]
[Route("api/reports")]
public sealed class ReportsApiController : ControllerBase
{
    private readonly IVehicleReportQuery _query;
    private readonly VehicleReportRequestParser _parser;
    private readonly ILogger<ReportsApiController> _logger;

    public ReportsApiController(
        IVehicleReportQuery query,
        VehicleReportRequestParser parser,
        ILogger<ReportsApiController> logger)
    {
        _query = query;
        _parser = parser;
        _logger = logger;
    }

    [HttpGet("vehicles")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Vehicles(
        [FromQuery] VehicleReportQueryRequest request,
        CancellationToken cancellationToken)
    {
        if (!_parser.TryParse(request, out var parameters, out var error))
        {
            return BadRequest(new { error = error ?? "پارامترهای جستجو نامعتبر است." });
        }

        try
        {
            var page = await _query.SearchAsync(parameters, cancellationToken);
            return Ok(page);
        }
        catch (ReportValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Vehicle report search failed.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = "ارتباط با پایگاه داده برقرار نشد؛ لطفاً دوباره تلاش کنید." });
        }
    }
}
