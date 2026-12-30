using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleDashboardQueryTests
{
    private const string StoredPlate = "۶۸ ایران ۱۱۴ ع ۹۸";
    private const string OtherPlate = "۱۲ ایران ۳۴۵ ب ۶۷";

    [Fact]
    public async Task GetCurrentDayPageAsync_UsesRollingLast24HoursInConfiguredTimezone()
    {
        var clock = CreateClock();
        var now = clock.LocalNow;
        var previousDayWithinWindow = now.Date.AddTicks(-1);
        var olderThan24Hours = now.AddHours(-24).AddTicks(-1);
        var future = now.AddMinutes(10);

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(1, previousDayWithinWindow, StoredPlate),
            CreateVehicle(2, olderThan24Hours, StoredPlate),
            CreateVehicle(3, now.AddHours(-1), OtherPlate, crimeCodes: "2056"),
            CreateVehicle(4, future, StoredPlate),
            CreateVehicle(5, now.AddHours(-20), StoredPlate, crimeCodes: "2020"));

        var query = CreateDashboardQuery(database, clock);
        var page = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 25 },
            CancellationToken.None);

        Assert.Contains(page.Items, item => item.Id == 1);
        Assert.DoesNotContain(page.Items, item => item.Id == 2);
        Assert.Contains(page.Items, item => item.Id == 3);
        Assert.DoesNotContain(page.Items, item => item.Id == 4);
        Assert.Contains(page.Items, item => item.Id == 5);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(3, page.DayTotalCount);
        Assert.Equal(1, page.DaySpeedViolationCount);
        Assert.Equal(1, page.DayWeightViolationCount);
        Assert.Equal(1, page.Page);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(1, page.TotalPages);
        Assert.True(page.Items.Zip(page.Items.Skip(1), (a, b) => a.Timestamp >= b.Timestamp).All(value => value));
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_ServerPaginatesWithStableUniqueOrder()
    {
        var clock = CreateClock();
        var timestamp = clock.LocalNow.AddHours(-1);

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            Enumerable.Range(1, 30)
                .Select(id => CreateVehicle(id, timestamp, StoredPlate))
                .ToArray());

        var query = CreateDashboardQuery(database, clock);

        var firstPage = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 25, Sort = "timestamp", SortDir = "desc" },
            CancellationToken.None);
        var secondPage = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 2, PageSize = 25, Sort = "timestamp", SortDir = "desc" },
            CancellationToken.None);

        Assert.Equal(30, firstPage.TotalCount);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(25, firstPage.Items.Count);
        Assert.Equal(5, secondPage.Items.Count);
        Assert.Equal(2, secondPage.Page);
        Assert.Equal(30, firstPage.DayTotalCount);
        Assert.Equal(
            Enumerable.Range(6, 25).Reverse().ToArray(),
            firstPage.Items.Select(item => item.Id).ToArray());
        Assert.Equal(new[] { 5, 4, 3, 2, 1 }, secondPage.Items.Select(item => item.Id).ToArray());
        Assert.Equal(
            Enumerable.Range(1, 30).OrderByDescending(id => id).ToArray(),
            firstPage.Items.Concat(secondPage.Items).Select(item => item.Id).ToArray());

        var clamped = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 99, PageSize = 25 },
            CancellationToken.None);
        Assert.Equal(2, clamped.Page);
        Assert.Equal(5, clamped.Items.Count);
        Assert.Equal(2, clamped.TotalPages);

        var largerPage = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 2, PageSize = 50 },
            CancellationToken.None);
        Assert.Equal(1, largerPage.Page);
        Assert.Equal(30, largerPage.Items.Count);
        Assert.Equal(1, largerPage.TotalPages);
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_AppliesPlateAndViolationFiltersAndReportsDayStats()
    {
        var clock = CreateClock();
        var now = clock.LocalNow;

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(1, now.AddMinutes(-50), StoredPlate),
            CreateVehicle(2, now.AddMinutes(-40), OtherPlate, crimeCodes: "2056"),
            CreateVehicle(3, now.AddMinutes(-30), StoredPlate, crimeCodes: "2056,2020"),
            CreateVehicle(4, now.AddHours(-25), StoredPlate, crimeCodes: "2056"),
            CreateVehicle(5, now.AddMinutes(-20), StoredPlate, crimeCodes: "2020"));

        var query = CreateDashboardQuery(database, clock);
        var plateFiltered = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest
            {
                Part1 = "۹۸",
                Letter = "ع",
                Part2 = "۱۱۴",
                Part3 = "۶۸",
                Page = 1,
                PageSize = 25
            },
            CancellationToken.None);

        Assert.Equal(new[] { 5, 3, 1 }, plateFiltered.Items.Select(item => item.Id).ToArray());
        Assert.Equal(3, plateFiltered.TotalCount);
        Assert.Equal(4, plateFiltered.DayTotalCount);
        Assert.Equal(2, plateFiltered.DaySpeedViolationCount);
        Assert.Equal(2, plateFiltered.DayWeightViolationCount);

        var speedAndPlate = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest
            {
                Part1 = "98",
                Letter = "ع",
                Part2 = "114",
                Part3 = "68",
                ViolationStatus = "speed",
                Page = 1,
                PageSize = 25
            },
            CancellationToken.None);

        Assert.Equal(new[] { 3 }, speedAndPlate.Items.Select(item => item.Id).ToArray());
        Assert.Equal(1, speedAndPlate.TotalCount);
        Assert.Equal(4, speedAndPlate.DayTotalCount);
        Assert.Equal(2, speedAndPlate.DaySpeedViolationCount);
        Assert.Equal(2, speedAndPlate.DayWeightViolationCount);

        var oldOrder = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest
            {
                Part1 = "۶۸",
                Letter = "ع",
                Part2 = "۱۱۴",
                Part3 = "۹۸",
                Page = 1,
                PageSize = 25
            },
            CancellationToken.None);

        Assert.Empty(oldOrder.Items);
        Assert.Equal(0, oldOrder.TotalCount);

        await Assert.ThrowsAsync<VehicleDashboardValidationException>(() =>
            query.GetCurrentDayPageAsync(
                new VehicleDashboardQueryRequest { ViolationStatus = "not-a-filter" },
                CancellationToken.None));
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_SwapsFirstAndLastSectionsForIndividualPartialAndEmptySearches()
    {
        var clock = CreateClock();
        var now = clock.LocalNow;

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(1, now.AddMinutes(-10), StoredPlate),
            CreateVehicle(2, now.AddMinutes(-5), OtherPlate));

        var query = CreateDashboardQuery(database, clock);

        var part1Full = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Part1 = "۹۸" },
            CancellationToken.None);
        Assert.Equal(new[] { 1 }, part1Full.Items.Select(item => item.Id).ToArray());

        var part3Full = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Part3 = "۶۸" },
            CancellationToken.None);
        Assert.Equal(new[] { 1 }, part3Full.Items.Select(item => item.Id).ToArray());

        var partialPart1 = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Part1 = "9" },
            CancellationToken.None);
        Assert.Equal(new[] { 1 }, partialPart1.Items.Select(item => item.Id).ToArray());

        var partialPart3 = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Part3 = "6" },
            CancellationToken.None);
        Assert.Equal(new[] { 1 }, partialPart3.Items.Select(item => item.Id).ToArray());

        var oldPart1Position = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Part1 = "۶۸" },
            CancellationToken.None);
        Assert.Empty(oldPart1Position.Items);

        var oldPart3Position = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Part3 = "۹۸" },
            CancellationToken.None);
        Assert.Empty(oldPart3Position.Items);

        var emptyFields = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest
            {
                Part1 = " ",
                Letter = "",
                Part2 = null,
                Part3 = "\t"
            },
            CancellationToken.None);
        Assert.Equal(new[] { 2, 1 }, emptyFields.Items.Select(item => item.Id).ToArray());
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_MapsRowsAndAggregatesAxlesForCurrentPageOnly()
    {
        var clock = CreateClock();
        var now = clock.LocalNow;

        using var database = new MonitoringTestDatabase();
        database.SeedLines(new LineRecord
        {
            Id = 7,
            LineCode = "L7",
            LineName = "خط هفت",
            IsActive = true
        });
        database.SeedVehicles(
            CreateVehicle(1, now.AddHours(-2), StoredPlate, crimeCodes: "2056,2020", axleCount: 2, lineId: 7),
            CreateVehicle(2, now.AddHours(-1), OtherPlate, axleCount: 4),
            CreateVehicle(3, now.AddHours(-25), StoredPlate, axleCount: 9));
        database.SeedAxles(
            new AxleRecord { Id = 100, VehicleId = 1, AxleIndex = 1, Weight = 1000, IsOverweight = false },
            new AxleRecord { Id = 101, VehicleId = 1, AxleIndex = 2, Weight = 2000, IsOverweight = true },
            new AxleRecord { Id = 102, VehicleId = 3, AxleIndex = 1, Weight = 9000, IsOverweight = true });

        var query = CreateDashboardQuery(database, clock);
        var page = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 25 },
            CancellationToken.None);

        Assert.Equal(new[] { 2, 1 }, page.Items.Select(item => item.Id).ToArray());

        var withAxles = page.Items[1];
        Assert.Equal("L7", withAxles.LineCode);
        Assert.Equal("خط هفت", withAxles.LineName);
        Assert.Equal(2, withAxles.AxleCount);
        Assert.Equal(1, withAxles.OverweightAxleCount);
        Assert.Equal(2000, withAxles.MaxAxleWeight);
        Assert.True(withAxles.SpeedViolation);
        Assert.True(withAxles.WeightViolation);
        Assert.Equal("both", withAxles.ViolationStatus);
        Assert.Equal("2056,2020", withAxles.CrimeCodes);

        var withoutAxles = page.Items[0];
        Assert.Equal(4, withoutAxles.AxleCount);
        Assert.Equal(0, withoutAxles.OverweightAxleCount);
        Assert.Null(withoutAxles.MaxAxleWeight);
        Assert.False(withoutAxles.SpeedViolation);
        Assert.False(withoutAxles.WeightViolation);
        Assert.Equal("none", withoutAxles.ViolationStatus);
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_GrossWeightMatchesPopupAxleQueryForMultipleVehicles()
    {
        var clock = CreateClock();
        var now = clock.LocalNow;

        using var database = new MonitoringTestDatabase();
        var first = CreateVehicle(1, now.AddMinutes(-2), StoredPlate);
        first.TotalWeight = 12000.5;
        first.TotalOverWeight = 250.25;
        var second = CreateVehicle(2, now.AddMinutes(-1), OtherPlate);
        second.TotalWeight = 18500;
        second.TotalOverWeight = 900;
        database.SeedVehicles(first, second);

        var dashboardQuery = CreateDashboardQuery(database, clock);
        var page = await dashboardQuery.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 25 },
            CancellationToken.None);
        var axleQuery = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var firstPopup = await axleQuery.GetAxlesAsync(first.Id, CancellationToken.None);
        var secondPopup = await axleQuery.GetAxlesAsync(second.Id, CancellationToken.None);

        var dashboardRows = page.Items.ToDictionary(item => item.Id);
        Assert.Equal(12000.5, dashboardRows[first.Id].GrossWeight);
        Assert.Equal(first.TotalWeight, dashboardRows[first.Id].GrossWeight);
        Assert.Equal(dashboardRows[first.Id].GrossWeight, firstPopup.GrossWeight);

        Assert.Equal(18500, dashboardRows[second.Id].GrossWeight);
        Assert.Equal(second.TotalWeight, dashboardRows[second.Id].GrossWeight);
        Assert.Equal(dashboardRows[second.Id].GrossWeight, secondPopup.GrossWeight);
        Assert.NotEqual(dashboardRows[first.Id].GrossWeight, dashboardRows[second.Id].GrossWeight);
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_EmptyDayReturnsEmptyPageAndZeroStats()
    {
        var clock = CreateClock();
        var now = clock.LocalNow;

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(1, now.AddHours(-25), StoredPlate));

        var query = CreateDashboardQuery(database, clock);
        var page = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 25 },
            CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
        Assert.Equal(0, page.DayTotalCount);
        Assert.Equal(0, page.TotalPages);
        Assert.Equal(1, page.Page);
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_CapsPageSizeAtMaximumDashboardRows()
    {
        var clock = CreateClock();
        var timestamp = clock.LocalNow.AddHours(-1);

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            Enumerable.Range(1, 250)
                .Select(id => CreateVehicle(id, timestamp, StoredPlate))
                .ToArray());

        var query = CreateDashboardQuery(database, clock, options =>
        {
            options.AllowedPageSizes = new[] { 500 };
            options.DefaultPageSize = 500;
        });

        var firstPage = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 500 },
            CancellationToken.None);
        var secondPage = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 2, PageSize = 500 },
            CancellationToken.None);

        Assert.Equal(200, firstPage.PageSize);
        Assert.Equal(200, firstPage.Items.Count);
        Assert.Equal(250, firstPage.TotalCount);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(50, secondPage.Items.Count);
        Assert.Equal(2, secondPage.Page);
        Assert.Equal(250, firstPage.Items.Concat(secondPage.Items).Select(item => item.Id).Distinct().Count());
    }

    private static ReportingClock CreateClock() =>
        new(Options.Create(new ReportingOptions { TimeZone = "Asia/Tehran" }));

    private static VehicleDashboardQuery CreateDashboardQuery(
        MonitoringTestDatabase database,
        ReportingClock clock,
        Action<ReportingOptions>? configure = null)
    {
        var reportingOptions = new ReportingOptions { TimeZone = clock.TimeZoneId };
        configure?.Invoke(reportingOptions);
        var options = Options.Create(reportingOptions);
        var codes = Options.Create(new ViolationCodeOptions());
        var reports = new VehicleReportQuery(database, codes, options);
        var parser = new VehicleReportRequestParser(options);
        return new VehicleDashboardQuery(reports, parser, clock, codes, database);
    }

    private static VehicleRecord CreateVehicle(
        int id,
        DateTime timestamp,
        string? plate,
        string? crimeCodes = null,
        int? axleCount = null,
        int? lineId = null) => new()
    {
        Id = id,
        Timestamp = timestamp,
        PlateNumber = plate,
        Speed = 80,
        AverageSpeed = 78,
        AxleCount = axleCount,
        TotalWeight = 12000,
        LineId = lineId,
        VehicleClass = 2,
        CrimeCodes = crimeCodes,
        MaxAllowedSpeedForClass = 100,
        MaxAllowedWeightForClass = 10000,
        TotalOverWeight = 250,
        PlateConfidence = 0.95
    };
}
