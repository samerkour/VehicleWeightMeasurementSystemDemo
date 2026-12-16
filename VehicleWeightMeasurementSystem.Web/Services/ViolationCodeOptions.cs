namespace VehicleWeightMeasurementSystem.Web.Services;

/// <summary>
/// Actual crime-code configuration shared with the existing application
/// (VehicleClassification section of appsettings). The web dashboard only
/// reads these values to classify rows; it never assigns crime codes.
/// </summary>
public sealed class ViolationCodeOptions
{
    public long CrimeCodeSpeedViolation { get; set; } = 2056;

    public long CrimeCodeWeightViolation { get; set; } = 2020;
}
