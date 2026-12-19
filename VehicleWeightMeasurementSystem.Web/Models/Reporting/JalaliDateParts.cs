namespace VehicleWeightMeasurementSystem.Web.Models.Reporting;

/// <summary>
/// A Jalali (Shamsi) calendar date. Components are stored numerically; only
/// display/export formatting converts them to Persian digits.
/// </summary>
public readonly record struct JalaliDateParts(int Year, int Month, int Day)
{
    public string ToAsciiString() => $"{Year:0000}/{Month:00}/{Day:00}";

    public string ToFileStamp() => $"{Year:0000}{Month:00}{Day:00}";
}
