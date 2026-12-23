using VehicleWeightMeasurementSystem.Web.Models;

namespace VehicleWeightMeasurementSystem.Web.Services;

/// <summary>
/// Thread-safe in-memory view of the newest vehicles plus the fingerprints used
/// to suppress duplicate SignalR notifications. The cache is the single source
/// of truth for newly connected browsers, so a browser never needs a full page
/// reload to obtain the current grid.
/// </summary>
public sealed class VehicleMonitorCache
{
    private readonly object _gate = new();
    private readonly Dictionary<int, VehicleMonitorRow> _rows = new();
    private readonly Dictionary<int, string> _fingerprints = new();

    private List<VehicleMonitorRow> _snapshot = new();

    private MonitorStatus _status = new()
    {
        DatabaseOnline = false,
        State = "starting",
        VehicleCount = 0
    };

    public IReadOnlyList<VehicleMonitorRow> GetSnapshot()
    {
        lock (_gate)
        {
            return _snapshot;
        }
    }

    public MonitorStatus GetStatus()
    {
        lock (_gate)
        {
            return _status;
        }
    }

    public void SetPollInterval(int pollIntervalMs)
    {
        lock (_gate)
        {
            _status = _status with { PollIntervalMs = Math.Max(1, pollIntervalMs) };
        }
    }

    public void ReplaceSnapshot(
        IReadOnlyList<VehicleMonitorRow> rows,
        int snapshotSize,
        int capacity)
    {
        lock (_gate)
        {
            _rows.Clear();
            _fingerprints.Clear();

            foreach (var row in rows)
            {
                _rows[row.Id] = row;
                _fingerprints[row.Id] = row.Fingerprint;
            }

            Prune(capacity);
            _snapshot = BuildSnapshot(snapshotSize);
            UpdateLatestVehicleUnsafe(rows);
            _status = _status with { VehicleCount = _snapshot.Count };
        }
    }

    /// <summary>
    /// Applies the rows read by the polling loop and returns only the rows whose
    /// display data actually changed. The returned list is the exact payload
    /// sent over SignalR, so unchanged rows are never re-broadcast.
    /// </summary>
    public IReadOnlyList<VehicleMonitorRow> Merge(
        IReadOnlyList<VehicleMonitorRow> rows,
        int snapshotSize,
        int capacity)
    {
        lock (_gate)
        {
            var changed = new List<VehicleMonitorRow>();

            foreach (var row in rows)
            {
                if (!_fingerprints.TryGetValue(row.Id, out var existing)
                    || !string.Equals(existing, row.Fingerprint, StringComparison.Ordinal))
                {
                    changed.Add(row);
                    _fingerprints[row.Id] = row.Fingerprint;
                }

                _rows[row.Id] = row;
            }

            if (changed.Count == 0)
            {
                return Array.Empty<VehicleMonitorRow>();
            }

            Prune(capacity);
            _snapshot = BuildSnapshot(snapshotSize);
            UpdateLatestVehicleUnsafe(changed);
            _status = _status with { VehicleCount = _snapshot.Count };

            return changed;
        }
    }

    public void MarkDatabaseOnline(long? lastMaxId = null)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            _status = _status with
            {
                DatabaseOnline = true,
                DatabaseError = null,
                LastPollAt = now,
                LastSuccessAt = now,
                LastMaxId = lastMaxId ?? _status.LastMaxId,
                State = "online",
                VehicleCount = _snapshot.Count
            };
        }
    }

    public void MarkDatabaseOffline(string error)
    {
        lock (_gate)
        {
            _status = _status with
            {
                DatabaseOnline = false,
                DatabaseError = error,
                LastPollAt = DateTimeOffset.UtcNow,
                State = "offline"
            };
        }
    }

    private void UpdateLatestVehicleUnsafe(IEnumerable<VehicleMonitorRow> rows)
    {
        DateTime? newest = null;

        foreach (var row in rows)
        {
            if (newest is null || row.Timestamp > newest.Value)
            {
                newest = row.Timestamp;
            }
        }

        if (newest is null)
        {
            return;
        }

        var newestOffset = new DateTimeOffset(
            DateTime.SpecifyKind(newest.Value, DateTimeKind.Local));

        if (_status.LastVehicleAt is null || newestOffset > _status.LastVehicleAt)
        {
            _status = _status with { LastVehicleAt = newestOffset };
        }
    }

    private void Prune(int capacity)
    {
        capacity = Math.Max(1, capacity);

        if (_rows.Count <= capacity)
        {
            return;
        }

        var keep = _rows.Keys
            .OrderByDescending(id => id)
            .Take(capacity)
            .ToHashSet();

        foreach (var id in _rows.Keys.Where(id => !keep.Contains(id)).ToArray())
        {
            _rows.Remove(id);
            _fingerprints.Remove(id);
        }
    }

    private List<VehicleMonitorRow> BuildSnapshot(int snapshotSize) =>
        _rows.Values
            .OrderByDescending(row => row.Timestamp)
            .ThenByDescending(row => row.Id)
            .Take(Math.Clamp(snapshotSize, 1, MonitoringOptions.MaxDashboardRows))
            .ToList();
}
