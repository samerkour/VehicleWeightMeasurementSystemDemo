using System.Globalization;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>
/// Jalali/Persian calendar helpers built on System.Globalization.PersianCalendar.
/// All conversions produce DateTime values with Kind=Unspecified representing
/// the local wall-clock time stored in dbo.Vehicles.Timestamp.
/// </summary>
public static class PersianDateHelper
{
    private const string PersianDigits = "\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9";

    private static readonly PersianCalendar Persian = new();

    public static string NormalizeDigits(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (c >= '\u06F0' && c <= '\u06F9')
            {
                chars[i] = (char)('0' + (c - '\u06F0'));
            }
            else if (c >= '\u0660' && c <= '\u0669')
            {
                chars[i] = (char)('0' + (c - '\u0660'));
            }
        }

        return new string(chars);
    }

    public static string ToPersianDigits(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (c >= '0' && c <= '9')
            {
                chars[i] = PersianDigits[c - '0'];
            }
        }

        return new string(chars);
    }

    public static bool TrySplitDateAndTime(string? input, out string datePart, out string? timePart)
    {
        datePart = string.Empty;
        timePart = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        var separatorIndex = trimmed.IndexOfAny(new[] { ' ', '\t' });
        if (separatorIndex < 0)
        {
            datePart = trimmed;
            return true;
        }

        datePart = trimmed[..separatorIndex];
        var rest = trimmed[(separatorIndex + 1)..].Trim();
        timePart = rest.Length == 0 ? null : rest;
        return true;
    }

    public static bool TryParseDate(string? text, out JalaliDateParts date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = NormalizeDigits(text).Trim();
        var parts = normalized.Split(new[] { '/', '-', '.' }, StringSplitOptions.TrimEntries);
        if (parts.Length != 3)
        {
            return false;
        }

        if (!TryParseInt(parts[0], out var year) ||
            !TryParseInt(parts[1], out var month) ||
            !TryParseInt(parts[2], out var day))
        {
            return false;
        }

        if (year < 1 || year > 9377 || month < 1 || month > 12 || day < 1 || day > 31)
        {
            return false;
        }

        try
        {
            if (day > Persian.GetDaysInMonth(year, month))
            {
                return false;
            }

            _ = Persian.ToDateTime(year, month, day, 0, 0, 0, 0);
        }
        catch (ArgumentException)
        {
            return false;
        }

        date = new JalaliDateParts(year, month, day);
        return true;
    }

    public static bool TryParseTime(string? text, out TimeOnly time, out bool hasSeconds)
    {
        time = default;
        hasSeconds = false;

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = NormalizeDigits(text).Trim();
        var parts = normalized.Split(new[] { ':', '\uFF1A' }, StringSplitOptions.TrimEntries);
        if (parts.Length is not (2 or 3))
        {
            return false;
        }

        if (!TryParseInt(parts[0], out var hour) ||
            !TryParseInt(parts[1], out var minute))
        {
            return false;
        }

        var second = 0;
        if (parts.Length == 3 && !TryParseInt(parts[2], out second))
        {
            return false;
        }

        if (hour < 0 || hour > 23 || minute < 0 || minute > 59 || second < 0 || second > 59)
        {
            return false;
        }

        time = new TimeOnly(hour, minute, second);
        hasSeconds = parts.Length == 3;
        return true;
    }

    /// <summary>
    /// Convert a Jalali date and optional wall-clock time to Gregorian.
    /// Kind is Unspecified; no UTC conversion is performed.
    /// </summary>
    public static DateTime ToGregorian(JalaliDateParts date, TimeOnly? time = null)
    {
        var value = time ?? new TimeOnly(0, 0);
        return DateTime.SpecifyKind(
            Persian.ToDateTime(date.Year, date.Month, date.Day, value.Hour, value.Minute, value.Second, 0),
            DateTimeKind.Unspecified);
    }

    public static string FormatJalaliDateTime(DateTime value, bool includeSeconds = true, bool persianDigits = true)
    {
        if (value == DateTime.MinValue || value == DateTime.MaxValue)
        {
            return string.Empty;
        }

        try
        {
            var year = Persian.GetYear(value);
            var month = Persian.GetMonth(value);
            var day = Persian.GetDayOfMonth(value);
            var ascii = $"{year:0000}/{month:00}/{day:00} {value.Hour:00}:{value.Minute:00}";
            if (includeSeconds)
            {
                ascii += $":{value.Second:00}";
            }

            return persianDigits ? ToPersianDigits(ascii) : ascii;
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    public static string FormatJalaliDate(DateTime value, bool persianDigits = true)
    {
        if (value == DateTime.MinValue || value == DateTime.MaxValue)
        {
            return string.Empty;
        }

        try
        {
            var ascii = $"{Persian.GetYear(value):0000}/{Persian.GetMonth(value):00}/{Persian.GetDayOfMonth(value):00}";
            return persianDigits ? ToPersianDigits(ascii) : ascii;
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    public static string FormatJalaliDate(JalaliDateParts date, bool persianDigits = true)
    {
        var ascii = date.ToAsciiString();
        return persianDigits ? ToPersianDigits(ascii) : ascii;
    }

    private static bool TryParseInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
