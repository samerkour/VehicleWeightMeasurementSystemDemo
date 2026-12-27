using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VehicleWeightMeasurementSystem.Web.Data;

namespace VehicleWeightMeasurementSystem.Web.Tests;

/// <summary>
/// Shared in-memory SQLite factory used by dashboard/axle query tests. It uses
/// the real MonitoringDbContext model while keeping each test isolated.
/// </summary>
internal sealed class MonitoringTestDatabase : IDbContextFactory<MonitoringDbContext>, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MonitoringDbContext> _options;

    public MonitoringTestDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MonitoringDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = CreateDbContext();
        context.Database.EnsureCreated();
    }

    public void SeedVehicles(params VehicleRecord[] vehicles)
    {
        using var context = CreateDbContext();
        context.Vehicles.AddRange(vehicles);
        context.SaveChanges();
    }

    public void SeedAxles(params AxleRecord[] axles)
    {
        using var context = CreateDbContext();
        context.Axles.AddRange(axles);
        context.SaveChanges();
    }

    public void SeedLines(params LineRecord[] lines)
    {
        using var context = CreateDbContext();
        context.Lines.AddRange(lines);
        context.SaveChanges();
    }

    public MonitoringDbContext CreateDbContext() => new(_options);

    public Task<MonitoringDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());

    public void Dispose()
    {
        _connection.Dispose();
    }
}
