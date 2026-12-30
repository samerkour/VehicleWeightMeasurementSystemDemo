using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Camera;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

public sealed class HomeController : Controller
{
    private readonly VehicleMonitorCache _cache;
    private readonly HikvisionStreamService _camera;
    private readonly ViolationCodeOptions _violationCodes;
    private readonly IVehicleDashboardQuery _dashboardQuery;
    private readonly ReportingOptions _reportingOptions;
    private readonly ILogger<HomeController> _logger;

    public HomeController(
        VehicleMonitorCache cache,
        HikvisionStreamService camera,
        IOptions<ViolationCodeOptions> violationCodes,
        IVehicleDashboardQuery dashboardQuery,
        IOptions<ReportingOptions> reportingOptions,
        ILogger<HomeController> logger)
    {
        _cache = cache;
        _camera = camera;
        _violationCodes = violationCodes.Value;
        _dashboardQuery = dashboardQuery;
        _reportingOptions = reportingOptions.Value;
        _logger = logger;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var allowedPageSizes = _reportingOptions.GetNormalizedPageSizes();
        var defaultPageSize = _reportingOptions.GetNormalizedDefaultPageSize();
        VehicleDashboardPage page;
        string? warning = null;

        try
        {
            page = await _dashboardQuery.GetCurrentDayPageAsync(
                new VehicleDashboardQueryRequest
                {
                    Page = 1,
                    PageSize = defaultPageSize,
                    Sort = "timestamp",
                    SortDir = "desc"
                },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not load last-24-hours dashboard rows.");
            warning = "دریافت رکوردهای ۲۴ ساعت گذشته از پایگاه داده انجام نشد؛ لطفاً دوباره تلاش کنید.";
            page = new VehicleDashboardPage
            {
                Page = 1,
                PageSize = defaultPageSize,
                Sort = "timestamp",
                SortDir = "desc"
            };
        }

        var model = new DashboardViewModel
        {
            Rows = page.Items,
            TotalCount = page.TotalCount,
            DayTotalCount = page.DayTotalCount,
            DaySpeedViolationCount = page.DaySpeedViolationCount,
            DayWeightViolationCount = page.DayWeightViolationCount,
            PageNumber = page.Page,
            PageSize = page.PageSize,
            TotalPages = page.TotalPages,
            Sort = page.Sort,
            SortDir = page.SortDir,
            AllowedPageSizes = allowedPageSizes,
            LoadWarning = warning,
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
