using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using VehicleWeightMeasurementSystem.Web.Controllers;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehiclesApiControllerTests
{
    [Fact]
    public async Task Image_NoImage_ReturnsExactPersianMessage()
    {
        var controller = CreateController(new VehicleImageResult(VehicleImageStatus.NoImage));

        var action = await controller.Image(123, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(action);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Equal(
            "تصویری برای این خودرو ثبت نشده است.",
            ReadMessage(json));
        Assert.DoesNotContain("FullPath", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("D:\\\\", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Image_UnavailableFile_ReturnsSafeMessageWithoutPath()
    {
        var controller = CreateController(new VehicleImageResult(VehicleImageStatus.InvalidPath));

        var action = await controller.Image(124, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(action);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Equal("فایل تصویر این خودرو در دسترس نیست.", ReadMessage(json));
        Assert.DoesNotContain("Cameras", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Image_DatabaseError_Returns500WithSafeMessage()
    {
        var controller = CreateController(new VehicleImageResult(VehicleImageStatus.DatabaseError));

        var action = await controller.Image(125, CancellationToken.None);

        var error = Assert.IsType<ObjectResult>(action);
        Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        var json = JsonSerializer.Serialize(error.Value);
        Assert.Equal("خطا در دریافت تصویر خودرو.", ReadMessage(json));
    }

    [Fact]
    public async Task Image_Found_ReturnsFileStreamWithMimeTypeAndNoStoreCache()
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var controller = CreateController(
            new VehicleImageResult(VehicleImageStatus.Found, stream, "image/png"));

        var action = await controller.Image(126, CancellationToken.None);

        var file = Assert.IsType<FileStreamResult>(action);
        Assert.Equal("image/png", file.ContentType);
        Assert.Same(stream, file.FileStream);
        Assert.Contains("no-store", controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void Latest_NeverReturnsMoreThan200Rows()
    {
        var cache = new VehicleMonitorCache();
        var rows = Enumerable.Range(1, 250)
            .Select(id => new VehicleMonitorRow
            {
                Id = id,
                Timestamp = new DateTime(2026, 1, 1).AddMinutes(id),
                Fingerprint = id.ToString()
            })
            .ToList();
        cache.ReplaceSnapshot(rows, snapshotSize: 500, capacity: 1500);
        var controller = CreateController(
            new VehicleImageResult(VehicleImageStatus.NoImage),
            cache);

        var action = controller.Latest(count: 500);

        var ok = Assert.IsType<OkObjectResult>(action.Result);
        var result = Assert.IsAssignableFrom<IReadOnlyList<VehicleMonitorRow>>(ok.Value);
        Assert.Equal(200, result.Count);
    }

    private static VehiclesApiController CreateController(
        VehicleImageResult imageResult,
        VehicleMonitorCache? cache = null)
    {
        var controller = new VehiclesApiController(
            cache ?? new VehicleMonitorCache(),
            new FakeVehicleImageService(imageResult))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        controller.HttpContext.RequestAborted = CancellationToken.None;
        return controller;
    }

    private static string? ReadMessage(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("message", out var message)
            ? message.GetString()
            : null;
    }

    private sealed class FakeVehicleImageService : IVehicleImageService
    {
        private readonly VehicleImageResult _result;

        public FakeVehicleImageService(VehicleImageResult result)
        {
            _result = result;
        }

        public Task<VehicleImageResult> GetLatestImageAsync(
            int vehicleId,
            CancellationToken cancellationToken) => Task.FromResult(_result);
    }
}
