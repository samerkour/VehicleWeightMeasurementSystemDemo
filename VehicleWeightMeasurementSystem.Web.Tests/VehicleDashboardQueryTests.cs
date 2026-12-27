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
    public async Task GetCurrentDayPageAsync_UsesConfiguredLocalDayBoundaries()
    {
        var clock = CreateClock();
        var today = clock.LocalNow.Date;

        using var database = new MonitoringTestDatabase();
        var olderDay = CreateVehicle(1, today.AddTicks(-1), StoredPlate);
        database.SeedVehicles(
            olderDay,
            CreateVehicle(2, today, StoredPlate),
            CreateVehicle(3, today.AddHours(12), OtherPlate, crimeCodes: "2056"),
            CreateVehicle(4, today.AddDays(1), StoredPlate),
            CreateVehicle(5, today.AddHours(23).AddMinutes(59).AddSeconds(59), StoredPlate));

        var query = CreateDashboardQuery(database, clock);
        var page = await query.GetCurrentDayPageAsync(
            new VehicleDashboardQueryRequest { Page = 1, PageSize = 25 },
            CancellationToken.None);

        Assert.Equal(new[] { 5, 3, 2 }, page.Items.Select(item => item.Id).ToArray());
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(3, page.DayTotalCount);
        Assert.Equal(1, page.DaySpeedViolationCount);
        Assert.Equal(0, page.DayWeightViolationCount);
        Assert.Equal(1, page.Page);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(1, page.TotalPages);
    }

    [Fact]
    public async Task GetCurrentDayPageAsync_ServerPaginatesWithStableUniqueOrder()
    {
        var clock = CreateClock();
        var today = clock.LocalNow.Date;
        var timestamp = today.AddHours(10);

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
        var today = clock.LocalNow.Date;

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(1, today.AddHours(8), StoredPlate),
            CreateVehicle(2, today.AddHours(9), OtherPlate, crimeCodes: "2056"),
            CreateVehicle(3, today.AddHours(10), StoredPlate, crimeCodes: "2056,2020"),
            CreateVehicle(4, today.AddDays(-1).AddHours(10), StoredPlate, crimeCodes: "2056"),
            CreateVehicle(5, today.AddHours(11), StoredPlate, crimeCodes: "2020"));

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
        var today = clock.LocalNow.Date;

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(1, today.AddHours(8), StoredPlate),
            CreateVehicle(2, today.AddHours(9), OtherPlate));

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
        var today = clock.LocalNow.Date;

        using var database = new MonitoringTestDatabase();
        database.SeedLines(new LineRecord
        {
            Id = 7,
            LineCode = "L7",
            LineName = "خط هفت",
            IsActive = true
        });
        database.SeedVehicles(
            CreateVehicle(1, today.AddHours(9), StoredPlate, crimeCodes: "2056,2020", axleCount: 2, lineId: 7),
            CreateVehicle(2, today.AddHours(10), OtherPlate, axleCount: 4),
            CreateVehicle(3, today.AddDays(-1).AddHours(10), StoredPlate, axleCount: 9));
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
    public async Task GetCurrentDayPageAsync_EmptyDayReturnsEmptyPageAndZeroStats()
    {
        var clock = CreateClock();
        var today = clock.LocalNow.Date;

        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(1, today.AddDays(-1), StoredPlate));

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

    private static ReportingClock CreateClock() =>
        new(Options.Create(new ReportingOptions { TimeZone = "Asia/Tehran" }));

    private static VehicleDashboardQuery CreateDashboardQuery(
        MonitoringTestDatabase database,
        ReportingClock clock)
    {
        var reportingOptions = Options.Create(new ReportingOptions { TimeZone = clock.TimeZoneId });
        var codes = Options.Create(new ViolationCodeOptions());
        var reports = new VehicleReportQuery(database, codes, reportingOptions);
        var parser = new VehicleReportRequestParser(reportingOptions);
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
