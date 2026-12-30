using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleAxleQueryTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task GetAxlesAsync_ExactAxleCount_ReturnsAllExpectedRowsInOrder(int axleCount)
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(10, "۶۸ ایران ۱۱۴ ع ۹۸", axleCount),
            CreateVehicle(11, "۱۲ ایران ۳۴۵ ب ۶۷", 99));
        database.SeedAxles(
            Enumerable.Range(1, axleCount)
                .Reverse()
                .Select(index => new AxleRecord
                {
                    Id = 100 + index,
                    VehicleId = 10,
                    AxleIndex = index,
                    Weight = index * 100,
                    IsOverweight = index == axleCount
                })
                .Concat(new[]
                {
                    new AxleRecord
                    {
                        Id = 900,
                        VehicleId = 11,
                        AxleIndex = 1,
                        Weight = 9999,
                        IsOverweight = true
                    }
                })
                .ToArray());

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(10, result.VehicleId);
        Assert.Equal(axleCount, result.ExpectedAxleCount);
        Assert.False(result.IsIncomplete);
        Assert.Equal(axleCount, result.Axles.Count);
        Assert.True(result.Axles.Count <= result.ExpectedAxleCount);
        Assert.Equal(
            Enumerable.Range(1, axleCount).ToArray(),
            result.Axles.Select(axle => axle.AxleIndex).ToArray());
        Assert.Equal(
            Enumerable.Range(1, axleCount).Select(index => index * 100d).ToArray(),
            result.Axles.Select(axle => axle.Weight).ToArray());
        Assert.DoesNotContain(result.Axles, axle => axle.Weight == 9999);
    }

    [Fact]
    public async Task GetAxlesAsync_MoreAxleRecordsThanAxleCount_ReturnsOnlyFirstExpected()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(10, "۶۸ ایران ۱۱۴ ع ۹۸", 2));
        database.SeedAxles(
            Enumerable.Range(1, 5)
                .Select(index => new AxleRecord
                {
                    Id = 100 + index,
                    VehicleId = 10,
                    AxleIndex = index,
                    Weight = index * 1000
                })
                .ToArray());

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(2, result.ExpectedAxleCount);
        Assert.False(result.IsIncomplete);
        Assert.Equal(new[] { 1, 2 }, result.Axles.Select(axle => axle.AxleIndex).ToArray());
        Assert.Equal(new[] { 1000d, 2000d }, result.Axles.Select(axle => axle.Weight).ToArray());
        Assert.Equal(2, result.Axles.Count);
    }

    [Fact]
    public async Task GetAxlesAsync_FewerAxleRecordsThanAxleCount_ReturnsAvailableAndMarksIncomplete()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(10, "۶۸ ایران ۱۱۴ ع ۹۸", 3));
        database.SeedAxles(
            new AxleRecord { Id = 101, VehicleId = 10, AxleIndex = 2, Weight = 2000 },
            new AxleRecord { Id = 102, VehicleId = 10, AxleIndex = 1, Weight = 1000 });

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(3, result.ExpectedAxleCount);
        Assert.True(result.IsIncomplete);
        Assert.Equal(new[] { 1, 2 }, result.Axles.Select(axle => axle.AxleIndex).ToArray());
        Assert.Equal(new[] { 1000d, 2000d }, result.Axles.Select(axle => axle.Weight).ToArray());
        Assert.Equal(2, result.Axles.Count);
    }

    [Fact]
    public async Task GetAxlesAsync_ExpectedAxlesButNoRecords_ReturnsEmptyAndMarksIncomplete()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(10, "۶۸ ایران ۱۱۴ ع ۹۸", 3));

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(3, result.ExpectedAxleCount);
        Assert.True(result.IsIncomplete);
        Assert.Empty(result.Axles);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetAxlesAsync_NullOrZeroAxleCount_ReturnsNoRowsEvenWhenAxlesExist(int? axleCount)
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(10, "۶۸ ایران ۱۱۴ ع ۹۸", axleCount));
        database.SeedAxles(
            new AxleRecord { Id = 101, VehicleId = 10, AxleIndex = 1, Weight = 1000 },
            new AxleRecord { Id = 102, VehicleId = 10, AxleIndex = 2, Weight = 2000 });

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(axleCount, result.ExpectedAxleCount);
        Assert.False(result.IsIncomplete);
        Assert.Empty(result.Axles);
    }

    [Fact]
    public async Task GetAxlesAsync_MapsAllFieldsOrderedByAxleIndexThenId()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(10, "۶۸ ایران ۱۱۴ ع ۹۸", 3),
            CreateVehicle(11, "۱۲ ایران ۳۴۵ ب ۶۷", 1));
        database.SeedAxles(
            new AxleRecord
            {
                Id = 103,
                VehicleId = 10,
                AxleIndex = 1,
                Weight = 1600,
                TimeMs = 50,
                Distance = 1.25,
                LengthToNext = 4.75,
                IsOverweight = null
            },
            new AxleRecord
            {
                Id = 101,
                VehicleId = 10,
                AxleIndex = 1,
                Weight = 1500,
                TimeMs = null,
                Distance = null,
                LengthToNext = 2.5,
                IsOverweight = false
            },
            new AxleRecord
            {
                Id = 102,
                VehicleId = 10,
                AxleIndex = 2,
                Weight = 2500.5,
                TimeMs = 1200.25,
                Distance = 3.5,
                LengthToNext = null,
                IsOverweight = true
            },
            new AxleRecord
            {
                Id = 104,
                VehicleId = 11,
                AxleIndex = 1,
                Weight = 9999,
                TimeMs = 10,
                Distance = 1,
                LengthToNext = 1,
                IsOverweight = true
            });

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(10, result.VehicleId);
        Assert.Equal("۶۸ ایران ۱۱۴ ع ۹۸", result.PlateNumber);
        Assert.Equal(3, result.ExpectedAxleCount);
        Assert.False(result.IsIncomplete);
        Assert.Equal(3, result.Axles.Count);
        Assert.Equal(new[] { 1, 1, 2 }, result.Axles.Select(axle => axle.AxleIndex).ToArray());
        Assert.Equal(new[] { 1500d, 1600d, 2500.5d }, result.Axles.Select(axle => axle.Weight).ToArray());
        Assert.Null(result.Axles[0].TimeMs);
        Assert.Null(result.Axles[0].Distance);
        Assert.Equal(2.5, result.Axles[0].LengthToNext);
        Assert.False(result.Axles[0].IsOverweight);
        Assert.Equal(50, result.Axles[1].TimeMs);
        Assert.Null(result.Axles[1].IsOverweight);
        Assert.Equal(1200.25, result.Axles[2].TimeMs);
        Assert.Equal(3.5, result.Axles[2].Distance);
        Assert.Null(result.Axles[2].LengthToNext);
        Assert.True(result.Axles[2].IsOverweight);
        Assert.DoesNotContain(result.Axles, axle => axle.Weight == 9999);
    }

    [Fact]
    public async Task GetAxlesAsync_MapsVehicleWeightFieldsAndUsesTotalWeightAsGrossWeight()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(
            10,
            "۶۸ ایران ۱۱۴ ع ۹۸",
            2,
            totalWeight: 12000.5,
            maxAllowedWeight: 10000,
            totalOverWeight: 250.25));

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Equal(10000, result.MaxAllowedWeightForClass);
        Assert.Equal(12000.5, result.TotalWeight);
        Assert.Equal(250.25, result.TotalOverWeight);
        Assert.Equal(12000.5, result.GrossWeight);
    }

    [Fact]
    public async Task GetAxlesAsync_ReturnsEachVehiclesGrossWeightFromTotalWeight()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(
            CreateVehicle(
                10,
                "۶۸ ایران ۱۱۴ ع ۹۸",
                2,
                totalWeight: 12000.5,
                maxAllowedWeight: 10000,
                totalOverWeight: 250.25),
            CreateVehicle(
                11,
                "۱۲ ایران ۳۴۵ ب ۶۷",
                3,
                totalWeight: 18500,
                maxAllowedWeight: 15000,
                totalOverWeight: 900));

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var first = await query.GetAxlesAsync(10, CancellationToken.None);
        var second = await query.GetAxlesAsync(11, CancellationToken.None);

        Assert.Equal(12000.5, first.GrossWeight);
        Assert.Equal(18500, second.GrossWeight);
        Assert.NotEqual(first.GrossWeight, second.GrossWeight);
    }

    [Fact]
    public async Task GetAxlesAsync_NullTotalWeight_ReturnsNullGrossWeight()
    {
        using var database = new MonitoringTestDatabase();
        database.SeedVehicles(CreateVehicle(
            10,
            "۶۸ ایران ۱۱۴ ع ۹۸",
            null,
            totalWeight: null,
            maxAllowedWeight: 10000,
            totalOverWeight: 250));

        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);
        var result = await query.GetAxlesAsync(10, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.Found, result.Status);
        Assert.Null(result.TotalWeight);
        Assert.Equal(250, result.TotalOverWeight);
        Assert.Null(result.GrossWeight);
    }

    [Fact]
    public async Task GetAxlesAsync_MissingVehicleReturnsVehicleNotFound()
    {
        using var database = new MonitoringTestDatabase();
        var query = new VehicleAxleQuery(database, NullLogger<VehicleAxleQuery>.Instance);

        var result = await query.GetAxlesAsync(999, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.VehicleNotFound, result.Status);
        Assert.Equal(999, result.VehicleId);
        Assert.Null(result.PlateNumber);
        Assert.Null(result.ExpectedAxleCount);
        Assert.Null(result.MaxAllowedWeightForClass);
        Assert.Null(result.TotalWeight);
        Assert.Null(result.TotalOverWeight);
        Assert.Null(result.GrossWeight);
        Assert.False(result.IsIncomplete);
        Assert.Empty(result.Axles);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task GetAxlesAsync_NonPositiveVehicleIdReturnsInvalid(int vehicleId)
    {
        var query = new VehicleAxleQuery(
            new ThrowingContextFactory(),
            NullLogger<VehicleAxleQuery>.Instance);

        var result = await query.GetAxlesAsync(vehicleId, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.InvalidVehicleId, result.Status);
        Assert.Equal(vehicleId, result.VehicleId);
        Assert.Null(result.ExpectedAxleCount);
        Assert.False(result.IsIncomplete);
        Assert.Empty(result.Axles);
    }

    [Fact]
    public async Task GetAxlesAsync_DatabaseFailureReturnsSafeStatusWithoutThrowing()
    {
        var query = new VehicleAxleQuery(
            new ThrowingContextFactory(),
            NullLogger<VehicleAxleQuery>.Instance);

        var result = await query.GetAxlesAsync(12, CancellationToken.None);

        Assert.Equal(VehicleAxleQueryStatus.DatabaseError, result.Status);
        Assert.Equal(12, result.VehicleId);
        Assert.Null(result.PlateNumber);
        Assert.Null(result.ExpectedAxleCount);
        Assert.False(result.IsIncomplete);
        Assert.Empty(result.Axles);
    }

    private static VehicleRecord CreateVehicle(
        int id,
        string? plate,
        int? axleCount,
        double? totalWeight = 1000,
        double maxAllowedWeight = 1000,
        double totalOverWeight = 0) => new()
    {
        Id = id,
        Timestamp = new DateTime(2026, 12, 27, 10, 0, 0),
        PlateNumber = plate,
        AxleCount = axleCount,
        TotalWeight = totalWeight,
        MaxAllowedWeightForClass = maxAllowedWeight,
        MaxAllowedSpeedForClass = 100,
        TotalOverWeight = totalOverWeight
    };

    private sealed class ThrowingContextFactory : IDbContextFactory<MonitoringDbContext>
    {
        public MonitoringDbContext CreateDbContext() =>
            throw new InvalidOperationException("Simulated database failure with SQL details.");

        public Task<MonitoringDbContext> CreateDbContextAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromException<MonitoringDbContext>(
                new InvalidOperationException("Simulated database failure with SQL details."));
    }
}
