using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Events;
using VehicleWeightMeasurementSystem.Web.Authentication;
using VehicleWeightMeasurementSystem.Web.Camera;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Hubs;
using VehicleWeightMeasurementSystem.Web.Services;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;

var builder = WebApplication.CreateBuilder(args);

// Use exactly one environment-specific configuration file:
//   Development -> appsettings.json
//   Production  -> appsettings.Production.json
// Clear the default providers so no implicit appsettings.{Environment}.json file
// is ever loaded. Secrets come from User Secrets in Development and from
// environment variables (or another host-provided provider) in Production.
builder.Configuration.Sources.Clear();

string configurationFile;
if (builder.Environment.IsDevelopment())
{
    configurationFile = "appsettings.json";
    builder.Configuration.AddJsonFile(configurationFile, optional: false, reloadOnChange: true);
    builder.Configuration.AddUserSecrets<Program>(optional: true);
}
else if (builder.Environment.IsProduction())
{
    configurationFile = "appsettings.Production.json";
    builder.Configuration.AddJsonFile(configurationFile, optional: false, reloadOnChange: true);
}
else
{
    throw new InvalidOperationException(
        $"Unsupported environment '{builder.Environment.EnvironmentName}'. " +
        "Set ASPNETCORE_ENVIRONMENT to Development or Production.");
}

// Environment variables and command-line arguments override the JSON file
// (and User Secrets in Development), so secrets never need to be committed.
builder.Configuration
    .AddEnvironmentVariables()
    .AddCommandLine(args);

// Authentication settings are read through IConfiguration into a strongly typed
// options object. Production leaves these values empty so credentials must come
// from environment variables or another secure provider.
var authenticationSettings = builder.Configuration
    .GetSection(AuthenticationSettings.SectionName)
    .Get<AuthenticationSettings>() ?? new AuthenticationSettings();
authenticationSettings.Validate();

// Serilog writes the same application logs to a rolling file. The console
// provider stays enabled, so logs are visible in both places.
var logLevelSection = builder.Configuration.GetSection("Logging:LogLevel");
var minimumLogLevel = ParseLogLevel(
    builder.Configuration["Serilog:MinimumLevel"] ?? logLevelSection["Default"],
    LogEventLevel.Information);
var fileLogLevel = ParseLogLevel(
    builder.Configuration["Serilog:FileLevel"],
    LogEventLevel.Information);

var configuredLogPath = builder.Configuration["Serilog:FilePath"];
var logFilePath = string.IsNullOrWhiteSpace(configuredLogPath)
    ? "logs/web-.log"
    : configuredLogPath;

var resolvedLogPath = Path.IsPathRooted(logFilePath)
    ? logFilePath
    : Path.Combine(builder.Environment.ContentRootPath, logFilePath);

var logDirectory = Path.GetDirectoryName(resolvedLogPath);
if (!string.IsNullOrWhiteSpace(logDirectory))
{
    Directory.CreateDirectory(logDirectory);
}

var retainedFileCount = Math.Max(
    1,
    builder.Configuration.GetValue<int?>("Serilog:RetainedFileCountLimit") ?? 14);
var fileSizeLimitBytes = Math.Max(
    1024 * 1024,
    builder.Configuration.GetValue<long?>("Serilog:FileSizeLimitBytes") ?? 10 * 1024 * 1024);

var loggerConfiguration = new LoggerConfiguration()
    .MinimumLevel.Is(minimumLogLevel)
    .MinimumLevel.Override("System", LogEventLevel.Warning)
    .Enrich.FromLogContext();

// Mirror the Logging:LogLevel per-category filters so noisy framework
// categories (for example EF Core connection/query failures) stay out of the log.
foreach (var category in logLevelSection.GetChildren())
{
    if (string.Equals(category.Key, "Default", StringComparison.OrdinalIgnoreCase))
    {
        continue;
    }

    if (TryParseLogLevel(category.Value, out var categoryLevel))
    {
        loggerConfiguration.MinimumLevel.Override(category.Key, categoryLevel);
    }
}

Log.Logger = loggerConfiguration
    .WriteTo.File(
        resolvedLogPath,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: retainedFileCount,
        fileSizeLimitBytes: fileSizeLimitBytes,
        rollOnFileSizeLimit: true,
        shared: true,
        restrictedToMinimumLevel: fileLogLevel,
        outputTemplate:
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

builder.Logging.AddSerilog(Log.Logger, dispose: false);

builder.Services.AddControllersWithViews(options =>
{
    // Validate the antiforgery token for every unsafe MVC request by default.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddSingleton<IPasswordHasher<object>>(_ => new PasswordHasher<object>());

// Read the browser-facing deployment protocol from configuration.
// true  = users access the application through HTTPS.
// false = users access the application through HTTP.
var useHttps = builder.Configuration.GetValue<bool?>("Hosting:UseHttps")
    ?? throw new InvalidOperationException(
        "Hosting:UseHttps must be configured in appsettings.json or appsettings.Production.json.");

var cookieSecurePolicy = useHttps
    ? CookieSecurePolicy.Always
    : CookieSecurePolicy.None;

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            CookieAuthenticationDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            CookieAuthenticationDefaults.AuthenticationScheme;

        options.DefaultSignInScheme =
            CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.Cookie.Name = ".VehicleWeightMeasurementSystem.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.Cookie.Path = "/";

        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ReturnUrlParameter = "returnUrl";

        options.ExpireTimeSpan =
            TimeSpan.FromMinutes(authenticationSettings.CookieExpirationMinutes);

        options.SlidingExpiration =
            authenticationSettings.SlidingExpiration;

        options.Events = new CookieAuthenticationEvents
        {
            OnSigningIn = context =>
            {
                context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Authentication")
                    .LogInformation(
                        "Authentication cookie is being issued. Scheme: {Scheme}, RequestScheme: {RequestScheme}",
                        context.Scheme.Name,
                        context.HttpContext.Request.Scheme);

                return Task.CompletedTask;
            },

            OnSignedIn = context =>
            {
                context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Authentication")
                    .LogInformation(
                        "Authentication cookie issued successfully. Scheme: {Scheme}",
                        context.Scheme.Name);

                return Task.CompletedTask;
            },

            OnValidatePrincipal = context =>
            {
                context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Authentication")
                    .LogDebug(
                        "Authentication cookie validated. Authenticated: {Authenticated}",
                        context.Principal?.Identity?.IsAuthenticated == true);

                return Task.CompletedTask;
            },

            OnRedirectToLogin = context =>
                HandleAuthenticationRedirect(
                    context,
                    StatusCodes.Status401Unauthorized),

            OnRedirectToAccessDenied = context =>
                HandleAuthenticationRedirect(
                    context,
                    StatusCodes.Status403Forbidden)
        };
    });

// All endpoints require authentication by default.
// Login, AccessDenied and other public endpoints must explicitly use [AllowAnonymous].
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// Antiforgery cookie must use the same HTTP/HTTPS policy as the authentication cookie.
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = ".VehicleWeightMeasurementSystem.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});


// A fixed window per client IP protects the Login POST endpoint from brute force.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(
        AuthenticationDefaults.LoginRateLimitPolicy,
        httpContext => RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authenticationSettings.LoginAttemptsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        await LoginRateLimitResponse.WriteAsync(context.HttpContext, cancellationToken);
    };
});

builder.Services.Configure<AuthenticationSettings>(
    builder.Configuration.GetSection(AuthenticationSettings.SectionName));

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
        "Connection string 'DefaultConnection' is not configured. Set ConnectionStrings:DefaultConnection " +
        "in the environment-specific appsettings JSON file or provide the " +
        "ConnectionStrings__DefaultConnection environment variable.");
}

var commandTimeoutSeconds = builder.Configuration.GetValue<int?>("Monitoring:CommandTimeoutSeconds") ?? 60;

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
builder.Services.Configure<VehicleImageOptions>(builder.Configuration.GetSection("VehicleImages"));
builder.Services.Configure<ViolationCodeOptions>(builder.Configuration.GetSection("VehicleClassification"));
builder.Services.Configure<ReportingOptions>(builder.Configuration.GetSection("Reporting"));
builder.Services.Configure<CameraOptions>(builder.Configuration.GetSection("Camera"));

// Vehicle reports are read-only and use the same MonitoringDbContext factory.
builder.Services.AddSingleton<ReportingClock>();
builder.Services.AddSingleton<VehicleReportRequestParser>();
builder.Services.AddSingleton<IVehicleReportQuery, VehicleReportQuery>();
builder.Services.AddSingleton<IVehicleReportExcelExporter, VehicleReportExcelExporter>();

// Exactly one polling service instance: the singleton is also exposed to the
// diagnostics controller, and the hosted-service registration reuses it.
builder.Services.AddSingleton<VehicleMonitorCache>();
builder.Services.AddSingleton<IVehicleMonitorQuery, VehicleMonitorQuery>();
builder.Services.AddSingleton<IVehicleDashboardQuery, VehicleDashboardQuery>();
builder.Services.AddSingleton<IVehicleAxleQuery, VehicleAxleQuery>();
builder.Services.AddSingleton<IVehicleImageService, VehicleImageService>();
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

    if (useHttps)
    {
        app.UseHsts();
    }
}

if (useHttps)
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapControllers();
app.MapHub<VehicleMonitorHub>("/hubs/vehicles").RequireAuthorization();

try
{
    app.Run();
}
catch (Exception exception)
{
    Log.Fatal(exception, "Web application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

static LogEventLevel ParseLogLevel(string? value, LogEventLevel fallback) =>
    TryParseLogLevel(value, out var parsed) ? parsed : fallback;

// Browsers navigating to MVC pages are redirected to Login. API, SignalR and
// camera data requests receive proper 401/403 status codes instead of HTML.
static async Task HandleAuthenticationRedirect(
    RedirectContext<CookieAuthenticationOptions> context,
    int statusCode)
{
    if (IsDataEndpointRequest(context.Request))
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        await context.Response.WriteAsync(
            statusCode == StatusCodes.Status401Unauthorized
                ? "{\"error\":\"Authentication required.\"}"
                : "{\"error\":\"Access denied.\"}",
            context.HttpContext.RequestAborted);
        return;
    }

    context.Response.Redirect(context.RedirectUri);
}

static bool IsDataEndpointRequest(HttpRequest request) =>
    request.Path.StartsWithSegments(new PathString("/api"), StringComparison.OrdinalIgnoreCase) ||
    request.Path.StartsWithSegments(new PathString("/hubs"), StringComparison.OrdinalIgnoreCase) ||
    request.Path.StartsWithSegments(new PathString("/camera"), StringComparison.OrdinalIgnoreCase) ||
    string.Equals(
        request.Headers["X-Requested-With"].ToString(),
        "XMLHttpRequest",
        StringComparison.OrdinalIgnoreCase);

// appsettings.json uses Microsoft.Extensions.Logging level names ("Critical",
// "Trace"), while Serilog uses "Fatal", "Verbose". Accept both.
static bool TryParseLogLevel(string? value, out LogEventLevel level)
{
    level = LogEventLevel.Information;
    if (string.IsNullOrWhiteSpace(value))
    {
        return false;
    }

    if (Enum.TryParse<LogEventLevel>(value, ignoreCase: true, out var serilogLevel))
    {
        level = serilogLevel;
        return true;
    }

    if (Enum.TryParse<Microsoft.Extensions.Logging.LogLevel>(value, ignoreCase: true, out var microsoftLevel))
    {
        level = microsoftLevel switch
        {
            Microsoft.Extensions.Logging.LogLevel.Trace => LogEventLevel.Verbose,
            Microsoft.Extensions.Logging.LogLevel.Debug => LogEventLevel.Debug,
            Microsoft.Extensions.Logging.LogLevel.Information => LogEventLevel.Information,
            Microsoft.Extensions.Logging.LogLevel.Warning => LogEventLevel.Warning,
            Microsoft.Extensions.Logging.LogLevel.Error => LogEventLevel.Error,
            _ => LogEventLevel.Fatal
        };
        return true;
    }

    return false;
}
