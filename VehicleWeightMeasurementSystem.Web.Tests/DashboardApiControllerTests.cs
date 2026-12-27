using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using VehicleWeightMeasurementSystem.Web.Controllers;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class DashboardApiControllerTests
{
    [Fact]
    public async Task Vehicles_ReturnsServerPagedResult()
    {
        var expected = new VehicleDashboardPage
        {
            Items = new[]
            {
                new VehicleMonitorRow
                {
                    Id = 10,
                    Timestamp = new DateTime(2026, 12, 27, 10, 0, 0),
                    PlateNumber = "۶۸ ایران ۱۱۴ ع ۹۸",
                    AxleCount = 3
                }
            },
            TotalCount = 1,
            DayTotalCount = 40,
            Page = 2,
            PageSize = 25,
            TotalPages = 2,
            Sort = "timestamp",
            SortDir = "desc"
        };
        var controller = CreateController((request, _) => Task.FromResult(expected));

        var action = await controller.Vehicles(
            new VehicleDashboardQueryRequest { Page = 2, PageSize = 25 },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        Assert.Same(expected, ok.Value);
    }

    [Fact]
    public async Task Vehicles_ValidationError_ReturnsBadRequestWithMessage()
    {
        var controller = CreateController((_, _) =>
            Task.FromException<VehicleDashboardPage>(
                new VehicleDashboardValidationException("پارامترهای جستجو نامعتبر است.")));

        var action = await controller.Vehicles(
            new VehicleDashboardQueryRequest(),
            CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(action);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(badRequest.Value));
        Assert.Equal(
            "پارامترهای جستجو نامعتبر است.",
            document.RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Vehicles_DatabaseFailure_Returns503WithoutLeakingExceptionDetails()
    {
        var controller = CreateController((_, _) =>
            Task.FromException<VehicleDashboardPage>(
                new InvalidOperationException("Simulated failure: SELECT * FROM dbo.Vehicles")));

        var action = await controller.Vehicles(
            new VehicleDashboardQueryRequest(),
            CancellationToken.None);

        var error = Assert.IsType<ObjectResult>(action);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, error.StatusCode);
        var json = JsonSerializer.Serialize(error.Value);
        Assert.DoesNotContain("SELECT", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Simulated failure", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", json, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(
            "ارتباط با پایگاه داده برقرار نشد؛ لطفاً دوباره تلاش کنید.",
            document.RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Vehicles_RequestCancelled_ReturnsEmptyResult()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var controller = CreateController((_, token) => Task.FromCanceled<VehicleDashboardPage>(token));

        var action = await controller.Vehicles(
            new VehicleDashboardQueryRequest(),
            cancellation.Token);

        Assert.IsType<EmptyResult>(action);
    }

    private static DashboardApiController CreateController(
        Func<VehicleDashboardQueryRequest, CancellationToken, Task<VehicleDashboardPage>> handler)
    {
        var controller = new DashboardApiController(
            new FakeVehicleDashboardQuery(handler),
            NullLogger<DashboardApiController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        return controller;
    }

    private sealed class FakeVehicleDashboardQuery : IVehicleDashboardQuery
    {
        private readonly Func<VehicleDashboardQueryRequest, CancellationToken, Task<VehicleDashboardPage>> _handler;

        public FakeVehicleDashboardQuery(
            Func<VehicleDashboardQueryRequest, CancellationToken, Task<VehicleDashboardPage>> handler)
        {
            _handler = handler;
        }

        public Task<VehicleDashboardPage> GetCurrentDayPageAsync(
            VehicleDashboardQueryRequest request,
            CancellationToken cancellationToken) => _handler(request, cancellationToken);
    }
}
