using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Hubs;
using VehicleWeightMeasurementSystem.Web.Models;

namespace VehicleWeightMeasurementSystem.Web.Services;

/// <summary>
/// Single background polling loop. A PeriodicTimer keeps the five-second cadence
/// without ever starting a second overlapping cycle: each cycle is awaited before
/// the next tick is consumed.
/// </summary>
public sealed class VehiclePollingService : BackgroundService
{
    private readonly IVehicleMonitorQuery _query;
    private readonly VehicleMonitorCache _cache;
    private readonly IHubContext<VehicleMonitorHub> _hub;
    private readonly MonitoringOptions _options;
    private readonly ILogger<VehiclePollingService> _logger;

    private int _lastMaxId = -1;
    private string? _lastDatabaseError;

    public VehiclePollingService(
        IVehicleMonitorQuery query,
        VehicleMonitorCache cache,
        IHubContext<VehicleMonitorHub> hub,
        IOptions<MonitoringOptions> options,
        ILogger<VehiclePollingService> logger)
    {
        _query = query;
        _cache = cache;
        _hub = hub;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMs = Math.Max(250, _options.PollIntervalMs);
        _cache.SetPollInterval(intervalMs);

        _logger.LogInformation(
            "Vehicle polling started. Interval={IntervalMs}ms Snapshot={SnapshotSize} RecentWindow={RecentWindowSize}",
            intervalMs,
            _options.SnapshotSize,
            _options.RecentWindowSize);

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));

        try
        {
            do
            {
                await PollOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("Vehicle polling stopped");
        }
    }

    private async Task PollOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_lastMaxId < 0)
            {
                await InitializeAsync(cancellationToken);
            }
            else
            {
                await PollChangesAsync(cancellationToken);
            }

            _cache.MarkDatabaseOnline(_lastMaxId);

            if (_lastDatabaseError is not null)
            {
                _logger.LogInformation("Database connection restored; vehicle polling resumed");
                _lastDatabaseError = null;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var error = SanitizeDatabaseError(exception);
            _cache.MarkDatabaseOffline(error);

            if (!string.Equals(_lastDatabaseError, error, StringComparison.Ordinal))
            {
                _lastDatabaseError = error;
                _logger.LogError(
                    exception,
                    "Vehicle polling cycle failed. The dashboard stays available and will retry automatically.");
            }
            else
            {
                _logger.LogDebug(exception, "Vehicle polling cycle is still failing");
            }
        }
        finally
        {
            await BroadcastStatusAsync(cancellationToken);
        }
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var maxId = await _query.GetMaxIdAsync(cancellationToken);
        var snapshot = await _query.GetSnapshotAsync(
            Math.Min(Math.Max(1, _options.SnapshotSize), MonitoringOptions.MaxDashboardRows),
            cancellationToken);

        _cache.ReplaceSnapshot(
            snapshot,
            Math.Max(1, _options.SnapshotSize),
            Math.Max(1, _options.CacheCapacity));

        _lastMaxId = maxId;

        _logger.LogInformation(
            "Initial vehicle snapshot loaded. Rows={RowCount} LastMaxId={LastMaxId}",
            snapshot.Count,
            maxId);

        // Clients that connected before the first successful query received an
        // empty snapshot; this broadcast fills their grids without a page reload.
        await SafeSendAsync("Snapshot", snapshot, cancellationToken);
    }

    private async Task PollChangesAsync(CancellationToken cancellationToken)
    {
        var rows = await _query.GetChangesAsync(
            _lastMaxId,
            Math.Max(0, _options.RecentWindowSize),
            Math.Max(1, _options.MaxNewRowsPerCycle),
            cancellationToken);

        if (rows.Count == 0)
        {
            return;
        }

        var maxId = rows.Max(row => row.Id);
        if (maxId > _lastMaxId)
        {
            _lastMaxId = maxId;
        }

        var changed = _cache.Merge(
            rows,
            Math.Max(1, _options.SnapshotSize),
            Math.Max(1, _options.CacheCapacity));

        if (changed.Count > 0)
        {
            await SafeSendAsync("VehiclesUpdated", changed, cancellationToken);
        }
    }

    private async Task SafeSendAsync(
        string method,
        object payload,
        CancellationToken cancellationToken)
    {
        try
        {
            await _hub.Clients.All.SendAsync(method, payload, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Application is shutting down.
        }
        catch (Exception exception)
        {
            // A SignalR failure must never stop database polling.
            _logger.LogDebug(exception, "SignalR broadcast '{Method}' failed", method);
        }
    }

    private async Task BroadcastStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _hub.Clients.All.SendAsync(
                "StatusUpdated",
                _cache.GetStatus(),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Application is shutting down.
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Status broadcast failed");
        }
    }

    private static string SanitizeDatabaseError(Exception exception)
    {
        var message = exception.GetBaseException().Message;
        message = Regex.Replace(message, @"(Password|Pwd)\s*=\s*[^;]*", "$1=***", RegexOptions.IgnoreCase);
        message = Regex.Replace(message, @"(User ID|Uid)\s*=\s*[^;]*", "$1=***", RegexOptions.IgnoreCase);
        return message.Length > 400 ? message[..400] : message;
    }
}
