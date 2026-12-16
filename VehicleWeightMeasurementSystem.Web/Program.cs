using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using VehicleWeightMeasurementSystem.Web.Camera;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Hubs;
using VehicleWeightMeasurementSystem.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// appsettings.Local.json is optional and never committed. Environment variables
// (for example Camera__Password) are re-added afterwards so they always win.
builder.Configuration
    .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Services.AddControllersWithViews();

builder.Services
    .AddSignalR(options =>
    {
        options.MaximumReceiveMessageSize = 64 * 1024;
        options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        options.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
    })
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PayloadSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
    });

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Connection string 'DefaultConnection' is not configured. Set it in appsettings.json, appsettings.Local.json or the ConnectionStrings__DefaultConnection environment variable.");
}

var commandTimeoutSeconds = builder.Configuration.GetValue<int?>("Monitoring:CommandTimeoutSeconds") ?? 15;

builder.Services.AddDbContextFactory<MonitoringDbContext>(options =>
{
    options.UseSqlServer(connectionString, sql =>
    {
        sql.CommandTimeout(Math.Max(1, commandTimeoutSeconds));
        sql.EnableRetryOnFailure(maxRetryCount: 2, maxRetryDelay: TimeSpan.FromSeconds(2), errorNumbersToAdd: null);
    });

    // The dashboard is strictly read-only.
    options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
});

builder.Services.Configure<MonitoringOptions>(builder.Configuration.GetSection("Monitoring"));
builder.Services.Configure<ViolationCodeOptions>(builder.Configuration.GetSection("VehicleClassification"));
builder.Services.Configure<CameraOptions>(builder.Configuration.GetSection("Camera"));

// Exactly one polling service instance: the singleton is also exposed to the
// diagnostics controller, and the hosted-service registration reuses it.
builder.Services.AddSingleton<VehicleMonitorCache>();
builder.Services.AddSingleton<IVehicleMonitorQuery, VehicleMonitorQuery>();
builder.Services.AddSingleton<VehiclePollingService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<VehiclePollingService>());

// Exactly one camera streaming service instance, shared by the background worker
// and the status/reconnect endpoints. It never blocks the database poller.
builder.Services.AddSingleton<HikvisionStreamService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<HikvisionStreamService>());

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStaticFiles();
app.UseRouting();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapControllers();
app.MapHub<VehicleMonitorHub>("/hubs/vehicles");

app.Run();
