using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Controllers;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleAxlesControllerTests
{
    private static readonly JsonSerializerOptions CamelCaseJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("")]
    public async Task Axles_InvalidVehicleId_ReturnsBadRequestWithoutQuerying(string vehicleId)
    {
        var query = new FakeVehicleAxleQuery(CreateResult(VehicleAxleQueryStatus.VehicleNotFound));
        var controller = CreateController(query);

        var action = await controller.Axles(vehicleId, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(action);
        var json = JsonSerializer.Serialize(badRequest.Value, CamelCaseJson);
        Assert.Equal("شناسه خودرو نامعتبر است.", ReadMessage(json));
        Assert.Equal(0, query.Calls);
    }

    [Fact]
    public async Task Axles_MissingVehicle_Returns404WithSafeMessage()
    {
        var query = new FakeVehicleAxleQuery(CreateResult(VehicleAxleQueryStatus.VehicleNotFound));
        var controller = CreateController(query);

        var action = await controller.Axles("77", CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(action);
        var json = JsonSerializer.Serialize(notFound.Value, CamelCaseJson);
        Assert.Equal("خودروی مورد نظر یافت نشد.", ReadMessage(json));
        Assert.Equal(77, query.LastVehicleId);
    }

    [Fact]
    public async Task Axles_Found_ReturnsOnlySelectedVehicleFieldsExpectedCountAndDisplayedCount()
    {
        var result = new VehicleAxleResult(
            VehicleAxleQueryStatus.Found,
            12,
            "۶۸ ایران ۱۱۴ ع ۹۸",
            2,
            false,
            new[]
            {
                new VehicleAxleRow
                {
                    AxleIndex = 1,
                    Weight = 1500.5,
                    TimeMs = 120.25,
                    Distance = 1.5,
                    LengthToNext = 2.25,
                    IsOverweight = false
                },
                new VehicleAxleRow
                {
                    AxleIndex = 2,
                    Weight = 2200,
                    TimeMs = null,
                    Distance = null,
                    LengthToNext = null,
                    IsOverweight = true
                }
            })
        {
            MaxAllowedWeightForClass = 10000,
            TotalWeight = 12000.5,
            TotalOverWeight = 250.25,
            GrossWeight = 12000.5
        };
        var query = new FakeVehicleAxleQuery(result);
        var controller = CreateController(query);

        var action = await controller.Axles("12", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        var json = JsonSerializer.Serialize(ok.Value, CamelCaseJson);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(12, root.GetProperty("vehicleId").GetInt32());
        Assert.Equal("۶۸ ایران ۱۱۴ ع ۹۸", root.GetProperty("plateNumber").GetString());
        Assert.Equal(2, root.GetProperty("expectedAxleCount").GetInt32());
        Assert.Equal(2, root.GetProperty("totalCount").GetInt32());
        Assert.False(root.GetProperty("isIncomplete").GetBoolean());
        Assert.Equal(10000, root.GetProperty("maxAllowedWeightForClass").GetDouble());
        Assert.Equal(12000.5, root.GetProperty("totalWeight").GetDouble());
        Assert.Equal(250.25, root.GetProperty("totalOverWeight").GetDouble());
        Assert.Equal(12000.5, root.GetProperty("grossWeight").GetDouble());
        var axles = root.GetProperty("axles");
        Assert.Equal(2, axles.GetArrayLength());

        foreach (var axle in axles.EnumerateArray())
        {
            var names = axle.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
            Assert.Equal(
                new HashSet<string>(StringComparer.Ordinal)
                {
                    "axleIndex", "weight", "timeMs", "distance", "lengthToNext", "isOverweight"
                },
                names);
        }

        Assert.Equal(1, axles[0].GetProperty("axleIndex").GetInt32());
        Assert.Equal(1500.5, axles[0].GetProperty("weight").GetDouble());
        Assert.Equal(120.25, axles[0].GetProperty("timeMs").GetDouble());
        Assert.False(axles[0].GetProperty("isOverweight").GetBoolean());
        Assert.Equal(2, axles[1].GetProperty("axleIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, axles[1].GetProperty("timeMs").ValueKind);
        Assert.True(axles[1].GetProperty("isOverweight").GetBoolean());
        Assert.Contains("no-store", controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task Axles_NullWeightFields_ReturnsNullFieldsIncludingGrossWeight()
    {
        var result = new VehicleAxleResult(
            VehicleAxleQueryStatus.Found,
            12,
            "۶۸ ایران ۱۱۴ ع ۹۸",
            0,
            false,
            Array.Empty<VehicleAxleRow>());
        var controller = CreateController(new FakeVehicleAxleQuery(result));

        var action = await controller.Axles("12", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value, CamelCaseJson));
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("maxAllowedWeightForClass").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("totalWeight").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("totalOverWeight").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("grossWeight").ValueKind);
    }

    [Fact]
    public async Task Axles_FewerRowsThanExpected_ReturnsIncompleteFlagAndAvailableRows()
    {
        var result = new VehicleAxleResult(
            VehicleAxleQueryStatus.Found,
            12,
            "۶۸ ایران ۱۱۴ ع ۹۸",
            3,
            true,
            new[]
            {
                new VehicleAxleRow { AxleIndex = 1, Weight = 1500 },
                new VehicleAxleRow { AxleIndex = 2, Weight = 2200 }
            });
        var controller = CreateController(new FakeVehicleAxleQuery(result));

        var action = await controller.Axles("12", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value, CamelCaseJson));
        var root = document.RootElement;
        Assert.Equal(3, root.GetProperty("expectedAxleCount").GetInt32());
        Assert.Equal(2, root.GetProperty("totalCount").GetInt32());
        Assert.True(root.GetProperty("isIncomplete").GetBoolean());
        Assert.Equal(2, root.GetProperty("axles").GetArrayLength());
        Assert.True(root.GetProperty("totalCount").GetInt32() <= root.GetProperty("expectedAxleCount").GetInt32());
    }

    [Fact]
    public async Task Axles_NoAxles_ReturnsFoundWithEmptyArray()
    {
        var result = new VehicleAxleResult(
            VehicleAxleQueryStatus.Found,
            15,
            "۱۲ ایران ۳۴۵ ب ۶۷",
            0,
            false,
            Array.Empty<VehicleAxleRow>());
        var controller = CreateController(new FakeVehicleAxleQuery(result));

        var action = await controller.Axles("15", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value, CamelCaseJson));
        Assert.Equal(15, document.RootElement.GetProperty("vehicleId").GetInt32());
        Assert.Equal("۱۲ ایران ۳۴۵ ب ۶۷", document.RootElement.GetProperty("plateNumber").GetString());
        Assert.Equal(0, document.RootElement.GetProperty("expectedAxleCount").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("totalCount").GetInt32());
        Assert.False(document.RootElement.GetProperty("isIncomplete").GetBoolean());
        Assert.Equal(0, document.RootElement.GetProperty("axles").GetArrayLength());
    }

    [Fact]
    public async Task Axles_NullExpectedAxleCount_ReturnsNullExpectedCountAndEmptyArray()
    {
        var result = new VehicleAxleResult(
            VehicleAxleQueryStatus.Found,
            16,
            "۱۲ ایران ۳۴۵ ب ۶۷",
            null,
            false,
            Array.Empty<VehicleAxleRow>());
        var controller = CreateController(new FakeVehicleAxleQuery(result));

        var action = await controller.Axles("16", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value, CamelCaseJson));
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("expectedAxleCount").ValueKind);
        Assert.Equal(0, root.GetProperty("totalCount").GetInt32());
        Assert.False(root.GetProperty("isIncomplete").GetBoolean());
        Assert.Equal(0, root.GetProperty("axles").GetArrayLength());
    }

    [Fact]
    public async Task Axles_DatabaseError_Returns500WithSafeMessage()
    {
        var controller = CreateController(
            new FakeVehicleAxleQuery(CreateResult(VehicleAxleQueryStatus.DatabaseError)));

        var action = await controller.Axles("12", CancellationToken.None);

        var error = Assert.IsType<ObjectResult>(action);
        Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        var json = JsonSerializer.Serialize(error.Value, CamelCaseJson);
        Assert.Equal("خطا در دریافت اطلاعات محورها؛ لطفاً دوباره تلاش کنید.", ReadMessage(json));
        Assert.DoesNotContain("SQL", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", json, StringComparison.OrdinalIgnoreCase);
    }

    private static VehicleAxleResult CreateResult(VehicleAxleQueryStatus status) =>
        new(status, 12, null, null, false, Array.Empty<VehicleAxleRow>());

    private static VehicleAxlesController CreateController(IVehicleAxleQuery query) =>
        new(query)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

    private static string? ReadMessage(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("message", out var message)
            ? message.GetString()
            : null;
    }

    private sealed class FakeVehicleAxleQuery : IVehicleAxleQuery
    {
        private readonly VehicleAxleResult _result;

        public FakeVehicleAxleQuery(VehicleAxleResult result)
        {
            _result = result;
        }

        public int Calls { get; private set; }

        public int? LastVehicleId { get; private set; }

        public Task<VehicleAxleResult> GetAxlesAsync(
            int vehicleId,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastVehicleId = vehicleId;
            return Task.FromResult(_result);
        }
    }
}
