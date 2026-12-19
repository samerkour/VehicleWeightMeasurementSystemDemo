using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;
using VehicleWeightMeasurementSystem.Web.Services;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

/// <summary>
/// Vehicle Reports page and Excel export. Both are read-only and query the
/// existing dbo.Vehicles / dbo.Lines tables without changing data or schema.
/// </summary>
public sealed class ReportsController : Controller
{
    private readonly IVehicleReportQuery _query;
    private readonly IVehicleReportExcelExporter _exporter;
    private readonly VehicleReportRequestParser _parser;
    private readonly ReportingClock _clock;
    private readonly ReportingOptions _options;
    private readonly ViolationCodeOptions _violationCodes;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(
        IVehicleReportQuery query,
        IVehicleReportExcelExporter exporter,
        VehicleReportRequestParser parser,
        ReportingClock clock,
        IOptions<ReportingOptions> options,
        IOptions<ViolationCodeOptions> violationCodes,
        ILogger<ReportsController> logger)
    {
        _query = query;
        _exporter = exporter;
        _parser = parser;
        _clock = clock;
        _options = options.Value;
        _violationCodes = violationCodes.Value;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        IReadOnlyList<LineOption> lines = Array.Empty<LineOption>();
        string? warning = null;

        try
        {
            lines = await _query.GetLinesAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not load lines for the vehicle reports page.");
            warning = "دریافت فهرست خطوط عبوری از پایگاه داده انجام نشد؛ سایر فیلترها در دسترس هستند.";
        }

        var model = new ReportPageViewModel
        {
            Lines = lines,
            ViolationCodes = _violationCodes,
            AllowedPageSizes = _options.GetNormalizedPageSizes(),
            DefaultPageSize = _options.GetNormalizedDefaultPageSize(),
            DefaultSort = "timestamp",
            DefaultSortDir = "desc",
            TodayJalali = PersianDateHelper.FormatJalaliDate(_clock.LocalNow, persianDigits: true),
            TimeZoneLabel = _clock.TimeZoneLabel,
            LoadWarning = warning
        };

        return View(model);
    }

    [HttpGet]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Export(
        [FromQuery] VehicleReportQueryRequest request,
        CancellationToken cancellationToken)
    {
        if (!_parser.TryParse(request, out var parameters, out var error))
        {
            return BadRequest(new { error = error ?? "پارامترهای گزارش نامعتبر است." });
        }

        try
        {
            var rows = await _query.GetExportRowsAsync(parameters, cancellationToken);
            var generatedLocal = _clock.LocalNow;
            var content = _exporter.Build(
                rows,
                parameters,
                generatedLocal,
                _clock.TimeZoneLabel,
                cancellationToken);
            var fileName = BuildFileName(parameters.Filter);

            return File(content, VehicleReportExcelExporter.ContentType, fileName);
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
            _logger.LogError(exception, "Vehicle report Excel export failed.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = "تهیه خروجی اکسل با خطا روبه‌رو شد؛ لطفاً دوباره تلاش کنید." });
        }
    }

    private static string BuildFileName(VehicleReportFilter filter)
    {
        var from = DateStamp(filter.FromDateJalali, filter.FromTimeText);
        var to = DateStamp(filter.ToDateJalali, filter.ToTimeText);

        var range = (from, to) switch
        {
            (not null, not null) => $"{from}_to_{to}",
            (not null, null) => $"from_{from}",
            (null, not null) => $"to_{to}",
            _ => "all"
        };

        return $"VehicleReport_{range}.xlsx";
    }

    private static string? DateStamp(JalaliDateParts? date, string? timeText)
    {
        if (!date.HasValue)
        {
            return null;
        }

        var stamp = $"{date.Value.Year:0000}-{date.Value.Month:00}-{date.Value.Day:00}";
        if (!string.IsNullOrWhiteSpace(timeText) &&
            PersianDateHelper.TryParseTime(timeText, out var time, out _))
        {
            stamp += $"_{time.Hour:00}{time.Minute:00}";
        }

        return stamp;
    }
}
