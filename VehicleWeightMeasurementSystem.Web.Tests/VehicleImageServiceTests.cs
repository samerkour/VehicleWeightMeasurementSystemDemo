using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Services;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleImageServiceTests : IDisposable
{
    private readonly string _tempRoot;

    public VehicleImageServiceTests()
    {
        _tempRoot = Path.Combine(
            Path.GetTempPath(),
            "vwms-image-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of temporary test files.
        }
    }

    [Fact]
    public async Task GetLatestImageAsync_PrefersNewestCapturedAtOverHigherId()
    {
        var root = CreateAllowedRoot();
        var olderPath = CreateFile(root, "older.jpg", new byte[] { 1, 2, 3 });
        var newerPath = CreateFile(root, "newer.png", new byte[] { 4, 5, 6, 7 });
        using var database = new TestDatabase();
        database.AddPhotos(
            Photo(10, 7, olderPath, new DateTime(2026, 1, 1, 8, 0, 0)),
            Photo(5, 7, newerPath, new DateTime(2026, 1, 2, 8, 0, 0)),
            Photo(99, 7, olderPath, null));
        var service = CreateService(database, root);

        var result = await service.GetLatestImageAsync(7, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.Found, result.Status);
        Assert.Equal("image/png", result.ContentType);
        Assert.NotNull(result.Content);
        using var stream = result.Content!;
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        Assert.Equal(new byte[] { 4, 5, 6, 7 }, memory.ToArray());
    }

    [Fact]
    public async Task GetLatestImageAsync_FallsBackToHighestIdWhenCapturedAtMissingAndIgnoresPlaceholder()
    {
        var root = CreateAllowedRoot();
        var firstPath = CreateFile(root, "first.jpg", new byte[] { 1 });
        var secondPath = CreateFile(root, "second.jpg", new byte[] { 2 });
        using var database = new TestDatabase();
        database.AddPhotos(
            Photo(11, 8, firstPath, null),
            Photo(20, 8, secondPath, null),
            Photo(30, 8, "-", null));
        var service = CreateService(database, root);

        var result = await service.GetLatestImageAsync(8, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.Found, result.Status);
        Assert.Equal("image/jpeg", result.ContentType);
        Assert.NotNull(result.Content);
        using var stream = result.Content!;
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        Assert.Equal(new byte[] { 2 }, memory.ToArray());
    }

    [Theory]
    [InlineData(".jpg", "image/jpeg")]
    [InlineData(".jpeg", "image/jpeg")]
    [InlineData(".png", "image/png")]
    [InlineData(".bmp", "image/bmp")]
    public async Task GetLatestImageAsync_ReturnsCorrectMimeType(string extension, string expectedMime)
    {
        var root = CreateAllowedRoot();
        var path = CreateFile(root, "photo" + extension, new byte[] { 1, 2 });
        using var database = new TestDatabase();
        database.AddPhotos(Photo(1, 21, path, new DateTime(2026, 1, 1)));
        var service = CreateService(database, root);

        var result = await service.GetLatestImageAsync(21, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.Found, result.Status);
        Assert.Equal(expectedMime, result.ContentType);
        result.Content?.Dispose();
    }

    [Fact]
    public async Task GetLatestImageAsync_MissingPhotoRecordReturnsNoImage()
    {
        var root = CreateAllowedRoot();
        using var database = new TestDatabase();
        database.AddPhotos(Photo(1, 30, "-", new DateTime(2026, 1, 1)));
        var service = CreateService(database, root);

        var result = await service.GetLatestImageAsync(31, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.NoImage, result.Status);
        Assert.Null(result.Content);
    }

    [Fact]
    public async Task GetLatestImageAsync_MissingFileReturnsFileUnavailable()
    {
        var root = CreateAllowedRoot();
        using var database = new TestDatabase();
        database.AddPhotos(Photo(1, 40, Path.Combine(root, "missing.jpg"), new DateTime(2026, 1, 1)));
        var service = CreateService(database, root);

        var result = await service.GetLatestImageAsync(40, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.FileUnavailable, result.Status);
        Assert.Null(result.Content);
    }

    [Fact]
    public async Task GetLatestImageAsync_RejectsFilesOutsideAllowedRootsAndTraversal()
    {
        var root = CreateAllowedRoot();
        var siblingRoot = Path.Combine(_tempRoot, "root-sibling");
        Directory.CreateDirectory(siblingRoot);
        var outsidePath = CreateFile(siblingRoot, "outside.jpg", new byte[] { 9 });
        var traversalPath = Path.Combine(root, "..", "root-sibling", "outside.jpg");

        using var database = new TestDatabase();
        database.AddPhotos(
            Photo(1, 50, outsidePath, new DateTime(2026, 1, 2)),
            Photo(2, 51, traversalPath, new DateTime(2026, 1, 2)),
            Photo(3, 52, "D:\\Cameras\\Line2\\not-configured.jpg", new DateTime(2026, 1, 2)));
        var service = CreateService(database, root);

        var siblingResult = await service.GetLatestImageAsync(50, CancellationToken.None);
        var traversalResult = await service.GetLatestImageAsync(51, CancellationToken.None);
        var unconfiguredRootResult = await service.GetLatestImageAsync(52, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.InvalidPath, siblingResult.Status);
        Assert.Equal(VehicleImageStatus.InvalidPath, traversalResult.Status);
        Assert.Equal(VehicleImageStatus.InvalidPath, unconfiguredRootResult.Status);
        Assert.Null(siblingResult.Content);
        Assert.Null(traversalResult.Content);
        Assert.Null(unconfiguredRootResult.Content);
    }

    [Fact]
    public async Task GetLatestImageAsync_RejectsUnsupportedAndAlternateDataStreamExtensions()
    {
        var root = CreateAllowedRoot();
        var textPath = CreateFile(root, "photo.txt", new byte[] { 1 });
        var adsPath = Path.Combine(root, "photo.jpg:secret");
        using var database = new TestDatabase();
        database.AddPhotos(
            Photo(1, 60, textPath, new DateTime(2026, 1, 2)),
            Photo(2, 61, adsPath, new DateTime(2026, 1, 2)));
        var service = CreateService(database, root);

        var textResult = await service.GetLatestImageAsync(60, CancellationToken.None);
        var adsResult = await service.GetLatestImageAsync(61, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.UnsupportedFormat, textResult.Status);
        Assert.Equal(VehicleImageStatus.InvalidPath, adsResult.Status);
    }

    [Fact]
    public async Task GetLatestImageAsync_DatabaseFailureReturnsDatabaseErrorWithoutThrowing()
    {
        var root = CreateAllowedRoot();
        var service = CreateService(new ThrowingDatabase(), root);

        var result = await service.GetLatestImageAsync(70, CancellationToken.None);

        Assert.Equal(VehicleImageStatus.DatabaseError, result.Status);
        Assert.Null(result.Content);
    }

    private string CreateAllowedRoot()
    {
        var root = Path.Combine(_tempRoot, "root");
        Directory.CreateDirectory(root);
        return root;
    }

    private static string CreateFile(string directory, string fileName, byte[] content)
    {
        var path = Path.Combine(directory, fileName);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static CameraPhotoRecord Photo(long id, int vehicleId, string fullPath, DateTime? capturedAt) =>
        new()
        {
            Id = id,
            VehicleId = vehicleId,
            FullPath = fullPath,
            CapturedAt = capturedAt,
            ImportedAt = capturedAt
        };

    private static VehicleImageService CreateService(
        IDbContextFactory<MonitoringDbContext> database,
        string allowedRoot) =>
        new(
            database,
            Options.Create(new VehicleImageOptions
            {
                AllowedRoots = new[] { allowedRoot },
                MaxFileSizeBytes = 1024 * 1024
            }),
            NullLogger<VehicleImageService>.Instance);

    private sealed class TestDatabase : IDbContextFactory<MonitoringDbContext>, IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<MonitoringDbContext> _options;

        public TestDatabase()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _options = new DbContextOptionsBuilder<MonitoringDbContext>()
                .UseSqlite(_connection)
                .Options;

            using var context = CreateDbContext();
            context.Database.EnsureCreated();
        }

        public MonitoringDbContext CreateDbContext() => new(_options);

        public void AddPhotos(params CameraPhotoRecord[] photos)
        {
            using var context = CreateDbContext();
            context.CameraPhotos.AddRange(photos);
            context.SaveChanges();
        }

        public void Dispose() => _connection.Dispose();
    }

    private sealed class ThrowingDatabase : IDbContextFactory<MonitoringDbContext>
    {
        public MonitoringDbContext CreateDbContext() =>
            throw new InvalidOperationException("Simulated database failure.");
    }
}
