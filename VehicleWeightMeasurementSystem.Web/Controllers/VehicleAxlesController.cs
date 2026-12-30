using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

/// <summary>
/// On-demand axle details for one vehicle. Invalid identifiers, missing
/// vehicles and database failures are returned as safe JSON errors without
/// exposing SQL or exception details.
/// </summary>
[ApiController]
[Route("api/vehicles")]
public sealed class VehicleAxlesController : ControllerBase
{
    private readonly IVehicleAxleQuery _axleQuery;

    public VehicleAxlesController(IVehicleAxleQuery axleQuery)
    {
        _axleQuery = axleQuery;
    }

    [HttpGet("{vehicleId}/axles")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Axles(
        string vehicleId,
        CancellationToken cancellationToken)
    {
        if (HttpContext?.Response != null)
        {
            HttpContext.Response.Headers.CacheControl = "private, no-store, no-cache, must-revalidate";
        }

        if (!int.TryParse(
                vehicleId,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var parsedVehicleId) ||
            parsedVehicleId <= 0)
        {
            return BadRequest(new
            {
                code = "invalid_vehicle_id",
                message = "شناسه خودرو نامعتبر است."
            });
        }

        var result = await _axleQuery.GetAxlesAsync(parsedVehicleId, cancellationToken);

        return result.Status switch
        {
            VehicleAxleQueryStatus.Found => Ok(new
            {
                vehicleId = result.VehicleId,
                plateNumber = result.PlateNumber,
                expectedAxleCount = result.ExpectedAxleCount,
                totalCount = result.Axles.Count,
                isIncomplete = result.IsIncomplete,
                maxAllowedWeightForClass = result.MaxAllowedWeightForClass,
                totalWeight = result.TotalWeight,
                totalOverWeight = result.TotalOverWeight,
                grossWeight = result.GrossWeight,
                axles = result.Axles
            }),
            VehicleAxleQueryStatus.InvalidVehicleId => BadRequest(new
            {
                code = "invalid_vehicle_id",
                message = "شناسه خودرو نامعتبر است."
            }),
            VehicleAxleQueryStatus.VehicleNotFound => NotFound(new
            {
                code = "vehicle_not_found",
                message = "خودروی مورد نظر یافت نشد."
            }),
            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new
                {
                    code = "axle_database_error",
                    message = "خطا در دریافت اطلاعات محورها؛ لطفاً دوباره تلاش کنید."
                })
        };
    }
}
