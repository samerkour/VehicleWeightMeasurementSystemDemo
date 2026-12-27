using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Services;

public sealed class VehicleDashboardValidationException : Exception
{
    public VehicleDashboardValidationException(string message)
        : base(message)
    {
    }
}

public interface IVehicleDashboardQuery
{
    Task<VehicleDashboardPage> GetCurrentDayPageAsync(
        VehicleDashboardQueryRequest request,
        CancellationToken cancellationToken);
}

/// <summary>
/// Home dashboard query. The date range is always the current calendar day in
/// the configured reporting timezone, expressed as local wall-clock boundaries
/// matching dbo.Vehicles.Timestamp. Filtering, counting, sorting and paging are
/// executed by SQL Server; only the requested page is materialized.
/// </summary>
public sealed class VehicleDashboardQuery : IVehicleDashboardQuery
{
    private readonly IVehicleReportQuery _reports;
    private readonly VehicleReportRequestParser _parser;
    private readonly ReportingClock _clock;
    private readonly ViolationCodeOptions _codes;
    private readonly IDbContextFactory<MonitoringDbContext> _contextFactory;

    public VehicleDashboardQuery(
        IVehicleReportQuery reports,
        VehicleReportRequestParser parser,
        ReportingClock clock,
        IOptions<ViolationCodeOptions> codes,
        IDbContextFactory<MonitoringDbContext> contextFactory)
    {
        _reports = reports;
        _parser = parser;
        _clock = clock;
        _codes = codes.Value;
        _contextFactory = contextFactory;
    }

    public async Task<VehicleDashboardPage> GetCurrentDayPageAsync(
        VehicleDashboardQueryRequest request,
        CancellationToken cancellationToken)
    {
        request ??= new VehicleDashboardQueryRequest();

        var parserRequest = new VehicleReportQueryRequest
        {
            Plate = request.Plate,
            Part1 = request.Part1,
            Letter = request.Letter,
            Part2 = request.Part2,
            Part3 = request.Part3,
            ViolationStatus = request.ViolationStatus,
            Sort = request.Sort,
            SortDir = request.SortDir,
            Page = request.Page,
            PageSize = request.PageSize
        };

        if (!_parser.TryParse(parserRequest, out var parsed, out var error))
        {
            throw new VehicleDashboardValidationException(
                error ?? "پارامترهای جستجوی داشبورد نامعتبر است.");
        }

        var startOfDay = _clock.LocalNow.Date;
        var startOfNextDay = startOfDay.AddDays(1);

        // Current-day boundary is applied in SQL together with the existing
        // plate/violation filters. The report query uses Timestamp >= start
        // AND Timestamp < nextStart and applies the unique Id tiebreaker.
        var filtered = new VehicleReportFilter
        {
            FromInclusive = startOfDay,
            ToExclusive = startOfNextDay,
            PlateRaw = parsed.Filter.PlateRaw,
            PlateSearchTokens = parsed.Filter.PlateSearchTokens,
            Part1 = parsed.Filter.Part1,
            Letter = parsed.Filter.Letter,
            Part2 = parsed.Filter.Part2,
            Part3 = parsed.Filter.Part3,
            ViolationStatus = parsed.Filter.ViolationStatus
        };

        var reportPage = await _reports.SearchAsync(
            new VehicleReportQueryParameters
            {
                Filter = filtered,
                Sort = parsed.Sort,
                Descending = parsed.Descending,
                Page = parsed.Page,
                PageSize = parsed.PageSize
            },
            cancellationToken);

        var (speedToken, weightToken) = GetViolationTokens();
        var speedPredicate = VehicleReportQuery.BuildViolationPredicate(
            ViolationStatusFilter.Speed,
            speedToken,
            weightToken);
        var weightPredicate = VehicleReportQuery.BuildViolationPredicate(
            ViolationStatusFilter.Weight,
            speedToken,
            weightToken);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var pageIds = reportPage.Items.Select(item => item.Id).Distinct().ToArray();
        var axleStats = pageIds.Length == 0
            ? new Dictionary<int, AxleAggregate>()
            : await db.Axles.AsNoTracking()
                .Where(axle => pageIds.Contains(axle.VehicleId))
                .GroupBy(axle => axle.VehicleId)
                .Select(group => new AxleAggregate(
                    group.Key,
                    group.Count(),
                    group.Count(axle => axle.IsOverweight == true),
                    group.Max(axle => axle.Weight)))
                .ToDictionaryAsync(item => item.VehicleId, cancellationToken);

        var dayQuery = db.Vehicles.AsNoTracking()
            .Where(vehicle => vehicle.Timestamp >= startOfDay
                && vehicle.Timestamp < startOfNextDay);

        var dayTotal = await dayQuery.CountAsync(cancellationToken);
        var daySpeed = dayTotal == 0
            ? 0
            : await dayQuery.Where(speedPredicate).CountAsync(cancellationToken);
        var dayWeight = dayTotal == 0
            ? 0
            : await dayQuery.Where(weightPredicate).CountAsync(cancellationToken);

        var rows = new List<VehicleMonitorRow>(reportPage.Items.Count);
        foreach (var item in reportPage.Items)
        {
            var hasAxleRows = axleStats.TryGetValue(item.Id, out var axle);
            var row = new VehicleMonitorRow
            {
                Id = item.Id,
                Timestamp = item.Timestamp,
                PlateNumber = item.PlateNumber,
                VehicleClass = item.VehicleClass,
                LineCode = item.LineCode,
                LineName = item.LineName,
                Speed = item.Speed,
                AverageSpeed = item.AverageSpeed,
                GrossWeight = item.GrossWeight,
                StandardWeight = item.AllowedWeight,
                TotalOverWeight = item.OverWeight,
                AxleCount = hasAxleRows && axle!.Count > 0
                    ? axle.Count
                    : item.AxleCount ?? 0,
                OverweightAxleCount = hasAxleRows ? axle!.OverweightCount : 0,
                MaxAxleWeight = hasAxleRows ? axle!.MaxWeight : null,
                CrimeCodes = item.CrimeCodes,
                SpeedViolation = item.SpeedViolation,
                WeightViolation = item.WeightViolation,
                ViolationStatus = item.ViolationStatus,
                PlateConfidence = item.PlateConfidence
            };
            row.Fingerprint = BuildFingerprint(row);
            rows.Add(row);
        }

        return new VehicleDashboardPage
        {
            Items = rows,
            TotalCount = reportPage.TotalCount,
            DayTotalCount = dayTotal,
            DaySpeedViolationCount = daySpeed,
            DayWeightViolationCount = dayWeight,
            Page = reportPage.Page,
            PageSize = reportPage.PageSize,
            TotalPages = reportPage.TotalPages,
            Sort = MapToDashboardSort(parsed.Sort),
            SortDir = reportPage.SortDir
        };
    }

    private (string SpeedToken, string WeightToken) GetViolationTokens() =>
        (_codes.CrimeCodeSpeedViolation.ToString(CultureInfo.InvariantCulture),
         _codes.CrimeCodeWeightViolation.ToString(CultureInfo.InvariantCulture));

    private static string MapToDashboardSort(string sort) => sort switch
    {
        "plate" => "plate",
        "speed" => "speed",
        "grossWeight" => "grossWeight",
        "allowedWeight" => "standardWeight",
        "overWeight" => "totalOverWeight",
        "axleCount" => "axleCount",
        "crimeCodes" => "crimeCodes",
        "violation" => "violation",
        _ => "timestamp"
    };

    private static string BuildFingerprint(VehicleMonitorRow row) =>
        $"{row.Id}|{row.Timestamp.Ticks}|{row.PlateNumber}|{row.VehicleClass}|{row.LineCode}|" +
        $"{row.LineName}|{row.Speed}|{row.AverageSpeed}|{row.GrossWeight}|" +
        $"{row.StandardWeight}|{row.TotalOverWeight}|{row.AxleCount}|{row.OverweightAxleCount}|" +
        $"{row.MaxAxleWeight}|{row.CrimeCodes}|{row.SpeedViolation}|{row.WeightViolation}|" +
        $"{row.PlateConfidence}";

    private sealed record AxleAggregate(
        int VehicleId,
        int Count,
        int OverweightCount,
        double MaxWeight);
}
