using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models;

namespace VehicleWeightMeasurementSystem.Web.Services;

public interface IVehicleMonitorQuery
{
    Task<int> GetMaxIdAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<VehicleMonitorRow>> GetSnapshotAsync(int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<VehicleMonitorRow>> GetChangesAsync(
        int lastMaxId,
        int recentWindowSize,
        int maxRows,
        CancellationToken cancellationToken);
}

/// <summary>
/// Read-only queries for the monitoring dashboard.
///
/// Vehicles has no updated-at/rowversion column, so change detection uses:
///   1. Id greater than the last seen maximum (new rows), and
///   2. a small re-read of the newest existing IDs (updates to those rows,
///      including axle rows inserted after the vehicle row).
/// Both queries are index seeks; no full-table scan is performed.
///
/// Lines contains only a handful of rows, so it is loaded as a dictionary and
/// joined in memory. This keeps the hot query on the Vehicles clustered index
/// and lets EF Core translate ordering/limits cleanly.
/// </summary>
public sealed class VehicleMonitorQuery : IVehicleMonitorQuery
{
    private readonly IDbContextFactory<MonitoringDbContext> _contextFactory;
    private readonly ViolationCodeOptions _codes;

    public VehicleMonitorQuery(
        IDbContextFactory<MonitoringDbContext> contextFactory,
        IOptions<ViolationCodeOptions> codes)
    {
        _contextFactory = contextFactory;
        _codes = codes.Value;
    }

    public async Task<int> GetMaxIdAsync(CancellationToken cancellationToken)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Vehicles.AsNoTracking()
            .MaxAsync(v => (int?)v.Id, cancellationToken) ?? 0;
    }

    public async Task<IReadOnlyList<VehicleMonitorRow>> GetSnapshotAsync(
        int count,
        CancellationToken cancellationToken)
    {
        if (count <= 0)
        {
            return Array.Empty<VehicleMonitorRow>();
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var vehicles = await db.Vehicles.AsNoTracking()
            .OrderByDescending(vehicle => vehicle.Timestamp)
            .ThenByDescending(vehicle => vehicle.Id)
            .Take(count)
            .ToListAsync(cancellationToken);

        return await MaterializeAsync(db, vehicles, cancellationToken);
    }

    public async Task<IReadOnlyList<VehicleMonitorRow>> GetChangesAsync(
        int lastMaxId,
        int recentWindowSize,
        int maxRows,
        CancellationToken cancellationToken)
    {
        if (maxRows <= 0)
        {
            return Array.Empty<VehicleMonitorRow>();
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        // New rows: clustered-index range scan above the watermark.
        var newRows = await db.Vehicles.AsNoTracking()
            .Where(vehicle => vehicle.Id > lastMaxId)
            .OrderBy(vehicle => vehicle.Id)
            .Take(maxRows)
            .ToListAsync(cancellationToken);

        // Recent rows: a tiny backward clustered-index scan used to notice
        // updates and late-arriving axle rows for already-known vehicles.
        var recentRows = recentWindowSize > 0
            ? await db.Vehicles.AsNoTracking()
                .Where(vehicle => vehicle.Id <= lastMaxId)
                .OrderByDescending(vehicle => vehicle.Id)
                .Take(recentWindowSize)
                .ToListAsync(cancellationToken)
            : new List<VehicleRecord>();

        var merged = newRows
            .Concat(recentRows)
            .GroupBy(vehicle => vehicle.Id)
            .Select(group => group.First())
            .OrderByDescending(vehicle => vehicle.Timestamp)
            .ThenByDescending(vehicle => vehicle.Id)
            .ToList();

        return await MaterializeAsync(db, merged, cancellationToken);
    }

    private async Task<IReadOnlyList<VehicleMonitorRow>> MaterializeAsync(
        MonitoringDbContext db,
        IReadOnlyList<VehicleRecord> vehicles,
        CancellationToken cancellationToken)
    {
        if (vehicles.Count == 0)
        {
            return Array.Empty<VehicleMonitorRow>();
        }

        var ids = vehicles.Select(vehicle => vehicle.Id).Distinct().ToArray();

        // One set-based aggregate query for all axle rows of the selected
        // vehicles, using IX_Axles_VehicleId.
        var axleStats = await db.Axles.AsNoTracking()
            .Where(axle => ids.Contains(axle.VehicleId))
            .GroupBy(axle => axle.VehicleId)
            .Select(group => new AxleAggregate(
                group.Key,
                group.Count(),
                group.Count(axle => axle.IsOverweight == true),
                group.Max(axle => axle.Weight)))
            .ToDictionaryAsync(item => item.VehicleId, cancellationToken);

        // dbo.Lines has four rows; loading it per cycle is cheaper than a join
        // on every vehicle and keeps line changes visible immediately.
        var lines = await db.Lines.AsNoTracking()
            .ToDictionaryAsync(line => line.Id, cancellationToken);

        var result = new List<VehicleMonitorRow>(vehicles.Count);

        foreach (var vehicle in vehicles)
        {
            LineRecord? line = null;
            if (vehicle.LineId is int lineId)
            {
                lines.TryGetValue(lineId, out line);
            }

            var hasAxleRows = axleStats.TryGetValue(vehicle.Id, out var axle);

            var speedViolation = ContainsCode(vehicle.CrimeCodes, _codes.CrimeCodeSpeedViolation);
            var weightViolation = ContainsCode(vehicle.CrimeCodes, _codes.CrimeCodeWeightViolation);
            var violationStatus = speedViolation && weightViolation
                ? "both"
                : speedViolation
                    ? "speed"
                    : weightViolation
                        ? "weight"
                        : "none";

            var row = new VehicleMonitorRow
            {
                Id = vehicle.Id,
                Timestamp = vehicle.Timestamp,
                PlateNumber = vehicle.PlateNumber,
                VehicleClass = vehicle.VehicleClass,
                LineId = vehicle.LineId,
                LineCode = line?.LineCode,
                LineName = line?.LineName,
                Speed = vehicle.Speed,
                AverageSpeed = vehicle.AverageSpeed,
                GrossWeight = vehicle.TotalWeight,
                StandardWeight = vehicle.MaxAllowedWeightForClass,
                TotalOverWeight = vehicle.TotalOverWeight,
                AxleCount = hasAxleRows && axle!.Count > 0
                    ? axle.Count
                    : vehicle.AxleCount ?? 0,
                OverweightAxleCount = hasAxleRows ? axle!.OverweightCount : 0,
                MaxAxleWeight = hasAxleRows ? axle!.MaxWeight : null,
                CrimeCodes = vehicle.CrimeCodes,
                SpeedViolation = speedViolation,
                WeightViolation = weightViolation,
                ViolationStatus = violationStatus,
                PlateConfidence = vehicle.PlateConfidence,
                Allowed = vehicle.Allowed,
                WrongDirection = vehicle.WrongDirection
            };

            row.Fingerprint = BuildFingerprint(row);
            result.Add(row);
        }

        return result;
    }

    private static bool ContainsCode(string? crimeCodes, long code)
    {
        if (string.IsNullOrWhiteSpace(crimeCodes))
        {
            return false;
        }

        foreach (var token in crimeCodes.Split(
                     new[] { ',', ';', '|', ' ' },
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                && parsed == code)
            {
                return true;
            }
        }

        return false;
    }

    private static string BuildFingerprint(VehicleMonitorRow row) =>
        $"{row.Id}|{row.Timestamp.Ticks}|{row.PlateNumber}|{row.VehicleClass}|{row.LineId}|" +
        $"{row.LineCode}|{row.LineName}|{row.Speed}|{row.AverageSpeed}|{row.GrossWeight}|" +
        $"{row.StandardWeight}|{row.TotalOverWeight}|{row.AxleCount}|{row.OverweightAxleCount}|" +
        $"{row.MaxAxleWeight}|{row.CrimeCodes}|{row.SpeedViolation}|{row.WeightViolation}|" +
        $"{row.PlateConfidence}|{row.Allowed}|{row.WrongDirection}";

    private sealed record AxleAggregate(
        int VehicleId,
        int Count,
        int OverweightCount,
        double MaxWeight);
}
