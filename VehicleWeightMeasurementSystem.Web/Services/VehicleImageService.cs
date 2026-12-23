using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;

namespace VehicleWeightMeasurementSystem.Web.Services;

public enum VehicleImageStatus
{
    Found,
    NoImage,
    InvalidPath,
    FileUnavailable,
    UnsupportedFormat,
    DatabaseError
}

public sealed record VehicleImageResult(
    VehicleImageStatus Status,
    Stream? Content = null,
    string? ContentType = null);

public interface IVehicleImageService
{
    Task<VehicleImageResult> GetLatestImageAsync(int vehicleId, CancellationToken cancellationToken);
}

/// <summary>
/// Resolves the latest CameraPhotos.FullPath for a vehicle on the server and
/// streams it only after validating the path against the configured storage
/// roots. The raw filesystem path never leaves this service.
/// </summary>
public sealed class VehicleImageService : IVehicleImageService
{
    private static readonly IReadOnlyDictionary<string, string> ContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".bmp"] = "image/bmp"
        };

    private readonly IDbContextFactory<MonitoringDbContext> _contextFactory;
    private readonly VehicleImageOptions _options;
    private readonly ILogger<VehicleImageService> _logger;
    private readonly string[] _allowedRoots;

    public VehicleImageService(
        IDbContextFactory<MonitoringDbContext> contextFactory,
        IOptions<VehicleImageOptions> options,
        ILogger<VehicleImageService> logger)
    {
        _contextFactory = contextFactory;
        _options = options.Value;
        _logger = logger;

        _allowedRoots = _options.AllowedRoots
            .Where(root => !string.IsNullOrWhiteSpace(root))
            .Select(NormalizeRoot)
            .Where(root => root is not null)
            .Select(root => root!)
            .Distinct(PathComparer)
            .ToArray();
    }

    public async Task<VehicleImageResult> GetLatestImageAsync(
        int vehicleId,
        CancellationToken cancellationToken)
    {
        if (vehicleId <= 0)
        {
            return new VehicleImageResult(VehicleImageStatus.NoImage);
        }

        string? storedPath;
        try
        {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

            // CameraPhotos has no "is latest" flag. The verified schema has
            // CapturedAt (indexed) as the capture timestamp and Id (bigint PK,
            // clustered) as the insertion order. Prefer the newest capture and
            // use Id as a deterministic tie-breaker/fallback when CapturedAt is
            // missing. Placeholder paths ("-") are ignored.
            storedPath = await db.CameraPhotos.AsNoTracking()
                .Where(photo => photo.VehicleId == vehicleId
                    && photo.FullPath != null
                    && photo.FullPath != ""
                    && photo.FullPath != "-")
                .OrderByDescending(photo => photo.CapturedAt.HasValue)
                .ThenByDescending(photo => photo.CapturedAt)
                .ThenByDescending(photo => photo.Id)
                .Select(photo => photo.FullPath)
                .FirstOrDefaultAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to query CameraPhotos for vehicle {VehicleId}", vehicleId);
            return new VehicleImageResult(VehicleImageStatus.DatabaseError);
        }

        if (string.IsNullOrWhiteSpace(storedPath))
        {
            return new VehicleImageResult(VehicleImageStatus.NoImage);
        }

        var validation = ValidatePath(storedPath, out var fullPath, out var contentType);
        if (validation != VehicleImageStatus.Found)
        {
            return new VehicleImageResult(validation);
        }

        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists)
            {
                return new VehicleImageResult(VehicleImageStatus.FileUnavailable);
            }

            if ((info.Attributes & FileAttributes.ReparsePoint) != 0
                || ContainsReparsePointInParents(info.DirectoryName))
            {
                return new VehicleImageResult(VehicleImageStatus.InvalidPath);
            }

            var maxBytes = _options.MaxFileSizeBytes > 0
                ? _options.MaxFileSizeBytes
                : 25 * 1024 * 1024;

            if (info.Length > maxBytes)
            {
                return new VehicleImageResult(VehicleImageStatus.FileUnavailable);
            }

            var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024,
                useAsync: true);

            return new VehicleImageResult(VehicleImageStatus.Found, stream, contentType);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or System.Security.SecurityException)
        {
            _logger.LogWarning(
                exception,
                "Vehicle image file for vehicle {VehicleId} is not readable",
                vehicleId);
            return new VehicleImageResult(VehicleImageStatus.FileUnavailable);
        }
    }

    private VehicleImageStatus ValidatePath(
        string storedPath,
        out string fullPath,
        out string contentType)
    {
        fullPath = string.Empty;
        contentType = string.Empty;

        if (_allowedRoots.Length == 0)
        {
            return VehicleImageStatus.InvalidPath;
        }

        var candidate = storedPath.Trim();
        if (candidate.Length == 0 || candidate == "-" || !Path.IsPathRooted(candidate))
        {
            return VehicleImageStatus.InvalidPath;
        }

        try
        {
            fullPath = Path.GetFullPath(candidate);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return VehicleImageStatus.InvalidPath;
        }

        string? matchedRoot = null;
        foreach (var root in _allowedRoots)
        {
            if (IsUnderRoot(fullPath, root))
            {
                matchedRoot = root;
                break;
            }
        }

        if (matchedRoot is null)
        {
            return VehicleImageStatus.InvalidPath;
        }

        // Reject Windows alternate data streams (for example file.jpg:secret)
        // in the portion after the approved root.
        var relative = Path.GetRelativePath(matchedRoot, fullPath);
        if (relative.Contains(':', StringComparison.Ordinal))
        {
            return VehicleImageStatus.InvalidPath;
        }

        var extension = Path.GetExtension(fullPath);
        if (!ContentTypes.TryGetValue(extension, out var resolvedType))
        {
            return VehicleImageStatus.UnsupportedFormat;
        }

        contentType = resolvedType;
        return VehicleImageStatus.Found;
    }

    private bool ContainsReparsePointInParents(string? directoryPath)
    {
        if (string.IsNullOrEmpty(directoryPath))
        {
            return false;
        }

        var current = directoryPath;
        while (!string.IsNullOrEmpty(current))
        {
            var root = _allowedRoots.FirstOrDefault(
                allowed => string.Equals(allowed, current, PathComparison));
            if (root is not null)
            {
                return false;
            }

            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, PathComparison))
            {
                break;
            }

            current = parent;
        }

        return false;
    }

    private static bool IsUnderRoot(string candidate, string root)
    {
        var comparison = PathComparison;
        if (!candidate.StartsWith(root, comparison))
        {
            return false;
        }

        if (candidate.Length == root.Length)
        {
            return false;
        }

        if (root.EndsWith(Path.DirectorySeparatorChar)
            || root.EndsWith(Path.AltDirectorySeparatorChar))
        {
            return true;
        }

        return candidate[root.Length] == Path.DirectorySeparatorChar
            || candidate[root.Length] == Path.AltDirectorySeparatorChar;
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string? NormalizeRoot(string root)
    {
        try
        {
            var full = Path.GetFullPath(root.Trim());
            return Path.TrimEndingDirectorySeparator(full);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return null;
        }
    }
}
