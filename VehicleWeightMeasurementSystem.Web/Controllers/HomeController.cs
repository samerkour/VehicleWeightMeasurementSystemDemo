using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Camera;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

public sealed class HomeController : Controller
{
    private readonly VehicleMonitorCache _cache;
    private readonly HikvisionStreamService _camera;
    private readonly ViolationCodeOptions _violationCodes;

    public HomeController(
        VehicleMonitorCache cache,
        HikvisionStreamService camera,
        IOptions<ViolationCodeOptions> violationCodes)
    {
        _cache = cache;
        _camera = camera;
        _violationCodes = violationCodes.Value;
    }

    public IActionResult Index()
    {
        var model = new DashboardViewModel
        {
            Rows = _cache.GetSnapshot(),
            Status = _cache.GetStatus(),
            Camera = _camera.GetStatus(),
            ViolationCodes = _violationCodes
        };

        return View(model);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();
}
