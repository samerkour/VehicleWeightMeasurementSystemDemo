namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>User-facing validation error for report queries and exports.</summary>
public sealed class ReportValidationException : Exception
{
    public ReportValidationException(string message)
        : base(message)
    {
    }
}
