using Microsoft.EntityFrameworkCore;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models;

namespace VehicleWeightMeasurementSystem.Web.Services;

public interface IVehicleAxleQuery
{
    Task<VehicleAxleResult> GetAxlesAsync(
        int vehicleId,
        CancellationToken cancellationToken);
}

/// <summary>
/// On-demand read-only axle lookup for one vehicle. Vehicles.AxleCount is the
/// authoritative expected count: at most that many axles are returned, ordered
/// by AxleIndex (with Id as a deterministic tiebreaker). Only the selected
/// vehicle's rows are returned.
/// </summary>
public sealed class VehicleAxleQuery : IVehicleAxleQuery
{
    private readonly IDbContextFactory<MonitoringDbContext> _contextFactory;
    private readonly ILogger<VehicleAxleQuery> _logger;

    public VehicleAxleQuery(
        IDbContextFactory<MonitoringDbContext> contextFactory,
        ILogger<VehicleAxleQuery> logger)
    {
        _contextFactory = contextFactory;
        _logger = logger;
    }

    public async Task<VehicleAxleResult> GetAxlesAsync(
        int vehicleId,
        CancellationToken cancellationToken)
    {
        if (vehicleId <= 0)
        {
            return new VehicleAxleResult(
                VehicleAxleQueryStatus.InvalidVehicleId,
                vehicleId,
                null,
                null,
                false,
                Array.Empty<VehicleAxleRow>());
        }

        try
        {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

            var vehicle = await db.Vehicles.AsNoTracking()
                .Where(item => item.Id == vehicleId)
                .Select(item => new
                {
                    item.Id,
                    item.PlateNumber,
                    item.AxleCount,
                    item.MaxAllowedWeightForClass,
                    item.TotalWeight,
                    item.TotalOverWeight
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (vehicle is null)
            {
                return new VehicleAxleResult(
                    VehicleAxleQueryStatus.VehicleNotFound,
                    vehicleId,
                    null,
                    null,
                    false,
                    Array.Empty<VehicleAxleRow>());
            }

            var expectedAxleCount = vehicle.AxleCount;
            if (expectedAxleCount is null || expectedAxleCount <= 0)
            {
                return new VehicleAxleResult(
                    VehicleAxleQueryStatus.Found,
                    vehicle.Id,
                    vehicle.PlateNumber,
                    expectedAxleCount,
                    false,
                    Array.Empty<VehicleAxleRow>())
                {
                    MaxAllowedWeightForClass = vehicle.MaxAllowedWeightForClass,
                    TotalWeight = vehicle.TotalWeight,
                    TotalOverWeight = vehicle.TotalOverWeight,
                    GrossWeight = vehicle.TotalWeight
                };
            }

            var axles = await db.Axles.AsNoTracking()
                .Where(axle => axle.VehicleId == vehicleId)
                .OrderBy(axle => axle.AxleIndex)
                .ThenBy(axle => axle.Id)
                .Take(expectedAxleCount.Value)
                .Select(axle => new VehicleAxleRow
                {
                    AxleIndex = axle.AxleIndex,
                    Weight = axle.Weight,
                    TimeMs = axle.TimeMs,
                    Distance = axle.Distance,
                    LengthToNext = axle.LengthToNext,
                    IsOverweight = axle.IsOverweight
                })
                .ToListAsync(cancellationToken);

            return new VehicleAxleResult(
                VehicleAxleQueryStatus.Found,
                vehicle.Id,
                vehicle.PlateNumber,
                expectedAxleCount,
                axles.Count < expectedAxleCount.Value,
                axles)
            {
                MaxAllowedWeightForClass = vehicle.MaxAllowedWeightForClass,
                TotalWeight = vehicle.TotalWeight,
                TotalOverWeight = vehicle.TotalOverWeight,
                GrossWeight = vehicle.TotalWeight
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to query Axles for vehicle {VehicleId}",
                vehicleId);
            return new VehicleAxleResult(
                VehicleAxleQueryStatus.DatabaseError,
                vehicleId,
                null,
                null,
                false,
                Array.Empty<VehicleAxleRow>());
        }
    }
}
