using VehicleWeightMeasurementSystem.Web.Models;
using VehicleWeightMeasurementSystem.Web.Services;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleMonitorCacheTests
{
    [Fact]
    public void ReplaceSnapshot_ReturnsAtMost200NewestRowsOrderedByTimestampThenId()
    {
        var cache = new VehicleMonitorCache();
        var rows = Enumerable.Range(1, 250)
            .Select(id => CreateRow(id, new DateTime(2026, 1, 1).AddMinutes(id)))
            .ToList();

        cache.ReplaceSnapshot(rows, snapshotSize: 500, capacity: 1500);

        var snapshot = cache.GetSnapshot();

        Assert.Equal(200, snapshot.Count);
        Assert.Equal(250, snapshot[0].Id);
        Assert.Equal(51, snapshot[^1].Id);
        Assert.True(snapshot.Zip(snapshot.Skip(1), (a, b) => a.Timestamp >= b.Timestamp).All(value => value));
    }

    [Fact]
    public void ReplaceSnapshot_UsesIdAsDeterministicTieBreaker()
    {
        var cache = new VehicleMonitorCache();
        var timestamp = new DateTime(2026, 2, 1, 12, 0, 0);
        var rows = Enumerable.Range(1, 230)
            .Select(id => CreateRow(id, timestamp))
            .ToList();

        cache.ReplaceSnapshot(rows, snapshotSize: 200, capacity: 1500);

        var snapshot = cache.GetSnapshot();

        Assert.Equal(200, snapshot.Count);
        Assert.Equal(Enumerable.Range(31, 200).Reverse(), snapshot.Select(row => row.Id));
    }

    [Fact]
    public void Merge_AddsNewRowAtTopTrimsOldestAndDeduplicatesRepeatedNotifications()
    {
        var cache = new VehicleMonitorCache();
        var start = new DateTime(2026, 3, 1, 8, 0, 0);
        var initial = Enumerable.Range(1, 200)
            .Select(id => CreateRow(id, start.AddMinutes(id)))
            .ToList();
        cache.ReplaceSnapshot(initial, snapshotSize: 200, capacity: 1500);

        var newRow = CreateRow(201, start.AddMinutes(201));
        var changed = cache.Merge(new[] { newRow }, snapshotSize: 200, capacity: 1500);

        Assert.Single(changed);
        var snapshot = cache.GetSnapshot();
        Assert.Equal(200, snapshot.Count);
        Assert.Equal(201, snapshot[0].Id);
        Assert.Equal(2, snapshot[^1].Id);
        Assert.DoesNotContain(snapshot, row => row.Id == 1);

        var repeated = cache.Merge(new[] { newRow }, snapshotSize: 200, capacity: 1500);
        Assert.Empty(repeated);
        Assert.Equal(200, cache.GetSnapshot().Count);
        Assert.Equal(200, cache.GetSnapshot().Select(row => row.Id).Distinct().Count());
    }

    [Fact]
    public void Merge_UpdatesExistingRowInPlaceWithoutDuplicatingIt()
    {
        var cache = new VehicleMonitorCache();
        var initial = Enumerable.Range(1, 200)
            .Select(id => CreateRow(id, new DateTime(2026, 4, 1).AddMinutes(id)))
            .ToList();
        cache.ReplaceSnapshot(initial, snapshotSize: 200, capacity: 1500);

        var updated = CreateRow(150, new DateTime(2026, 4, 1).AddMinutes(150), speed: 99);
        var changed = cache.Merge(new[] { updated }, snapshotSize: 200, capacity: 1500);

        Assert.Single(changed);
        Assert.Equal(200, cache.GetSnapshot().Count);
        Assert.Single(cache.GetSnapshot(), row => row.Id == 150);
        Assert.Equal(99, cache.GetSnapshot().Single(row => row.Id == 150).Speed);
    }

    private static VehicleMonitorRow CreateRow(int id, DateTime timestamp, double speed = 60) =>
        new()
        {
            Id = id,
            Timestamp = timestamp,
            PlateNumber = "۶۸ ایران ۱۱۴ ع ۹۸",
            Speed = speed,
            Fingerprint = $"{id}|{timestamp.Ticks}|{speed}"
        };
}
