namespace VehicleWeightMeasurementSystem.Web.Services;

/// <summary>
/// Security settings for serving vehicle images from CameraPhotos.FullPath.
/// Only files beneath these directories can ever be returned to a browser.
/// </summary>
public sealed class VehicleImageOptions
{
    public string[] AllowedRoots { get; set; } = Array.Empty<string>();

    public long MaxFileSizeBytes { get; set; } = 25 * 1024 * 1024;
}
