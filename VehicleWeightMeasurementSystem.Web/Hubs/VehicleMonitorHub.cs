using Microsoft.AspNetCore.SignalR;
using VehicleWeightMeasurementSystem.Web.Services;

namespace VehicleWeightMeasurementSystem.Web.Hubs;

/// <summary>
/// Push-only hub. Browsers never need to ask for data again after connecting:
/// the current snapshot is sent to the caller immediately and subsequent
/// changes are broadcast by VehiclePollingService.
/// </summary>
public sealed class VehicleMonitorHub : Hub
{
    private readonly VehicleMonitorCache _cache;

    public VehicleMonitorHub(VehicleMonitorCache cache)
    {
        _cache = cache;
    }

    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync(
            "Snapshot",
            _cache.GetSnapshot(),
            Context.ConnectionAborted);

        await Clients.Caller.SendAsync(
            "StatusUpdated",
            _cache.GetStatus(),
            Context.ConnectionAborted);

        await base.OnConnectedAsync();
    }
}
