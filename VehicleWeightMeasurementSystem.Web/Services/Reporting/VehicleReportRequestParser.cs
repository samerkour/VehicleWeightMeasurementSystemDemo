using System.Globalization;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>
/// Converts raw report query strings into validated parameters. Jalali date
/// and time inputs are validated with PersianCalendar and converted to
/// Gregorian wall-clock boundaries matching dbo.Vehicles.Timestamp.
/// </summary>
public sealed class VehicleReportRequestParser
{
    private static readonly Dictionary<string, string> SortAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["timestamp"] = "timestamp",
        ["time"] = "timestamp",
        ["date"] = "timestamp",
        ["plate"] = "plate",
        ["platenumber"] = "plate",
        ["line"] = "line",
        ["linename"] = "line",
        ["speed"] = "speed",
        ["averagespeed"] = "averageSpeed",
        ["grossweight"] = "grossWeight",
        ["totalweight"] = "grossWeight",
        ["weight"] = "grossWeight",
        ["allowedweight"] = "allowedWeight",
        ["standardweight"] = "allowedWeight",
        ["maxallowedweight"] = "allowedWeight",
        ["overweight"] = "overWeight",
        ["totaloverweight"] = "overWeight",
        ["excessweight"] = "overWeight",
        ["axlecount"] = "axleCount",
        ["axles"] = "axleCount",
        ["vehicleclass"] = "vehicleClass",
        ["class"] = "vehicleClass",
        ["crimecodes"] = "crimeCodes",
        ["codes"] = "crimeCodes",
        ["violation"] = "violation",
        ["violationstatus"] = "violation"
    };

    private readonly ReportingOptions _options;

    public VehicleReportRequestParser(IOptions<ReportingOptions> options)
    {
        _options = options.Value;
    }

    public bool TryParse(
        VehicleReportQueryRequest? request,
        out VehicleReportQueryParameters parameters,
        out string? error)
    {
        parameters = new VehicleReportQueryParameters();
        error = null;
        request ??= new VehicleReportQueryRequest();

        var fromInput = FirstNonEmpty(request.FromDate, request.From);
        var toInput = FirstNonEmpty(request.ToDate, request.To);

        if (!TryParseBound(
                fromInput,
                request.FromTime,
                "شروع",
                out var fromDate,
                out var fromTime,
                out _,
                out var fromTimeText,
                out error))
        {
            return false;
        }

        if (!TryParseBound(
                toInput,
                request.ToTime,
                "پایان",
                out var toDate,
                out var toTime,
                out var toTimeHasSeconds,
                out var toTimeText,
                out error))
        {
            return false;
        }

        DateTime? fromInclusive = null;
        DateTime? toExclusive = null;
        try
        {
            if (fromDate.HasValue)
            {
                fromInclusive = PersianDateHelper.ToGregorian(fromDate.Value, fromTime);
            }

            if (toDate.HasValue)
            {
                var toBase = PersianDateHelper.ToGregorian(toDate.Value, toTime);
                if (!toTime.HasValue)
                {
                    // Date-only end boundary: whole Jalali day, exclusive next midnight.
                    toExclusive = toBase.AddDays(1);
                }
                else if (toTimeHasSeconds)
                {
                    toExclusive = toBase.AddSeconds(1);
                }
                else
                {
                    // Minute-precision end time is inclusive through that minute.
                    toExclusive = toBase.AddMinutes(1);
                }
            }
        }
        catch (ArgumentException)
        {
            error = "بازه تاریخ انتخاب‌شده معتبر نیست.";
            return false;
        }

        if (fromInclusive.HasValue && toExclusive.HasValue && fromInclusive.Value >= toExclusive.Value)
        {
            error = "بازه زمانی نامعتبر است: زمان شروع باید قبل از زمان پایان باشد.";
            return false;
        }

        if (!TryParseOptionalDouble(request.MinGrossWeight, "حداقل وزن ناخالص", out var minGross, out error) ||
            !TryParseOptionalDouble(request.MaxGrossWeight, "حداکثر وزن ناخالص", out var maxGross, out error) ||
            !ValidateRange(minGross, maxGross, "وزن ناخالص", out error))
        {
            return false;
        }

        if (!TryParseOptionalDouble(request.MinAllowedWeight, "حداقل وزن مجاز", out var minAllowed, out error) ||
            !TryParseOptionalDouble(request.MaxAllowedWeight, "حداکثر وزن مجاز", out var maxAllowed, out error) ||
            !ValidateRange(minAllowed, maxAllowed, "وزن مجاز", out error))
        {
            return false;
        }

        if (!TryParseOptionalDouble(request.MinOverWeight, "حداقل اضافه‌بار", out var minOver, out error) ||
            !TryParseOptionalDouble(request.MaxOverWeight, "حداکثر اضافه‌بار", out var maxOver, out error) ||
            !ValidateRange(minOver, maxOver, "اضافه‌بار", out error))
        {
            return false;
        }

        if (!TryParseOptionalDouble(request.MinSpeed, "حداقل سرعت", out var minSpeed, out error) ||
            !TryParseOptionalDouble(request.MaxSpeed, "حداکثر سرعت", out var maxSpeed, out error) ||
            !ValidateRange(minSpeed, maxSpeed, "سرعت", out error))
        {
            return false;
        }

        if (!TryParseOptionalInt(request.MinAxleCount, "حداقل تعداد محور", out var minAxles, out error) ||
            !TryParseOptionalInt(request.MaxAxleCount, "حداکثر تعداد محور", out var maxAxles, out error) ||
            !ValidateRange(minAxles, maxAxles, "تعداد محور", out error))
        {
            return false;
        }

        if (!PersianPlateHelper.TryParseCrimeCodeTokens(request.CrimeCodes, out var crimeTokens))
        {
            error = "کد تخلف نامعتبر است؛ کدها باید عددی و با کاما جدا شوند.";
            return false;
        }

        if (!TryParseViolationStatus(request.ViolationStatus, out var violationStatus))
        {
            error = "وضعیت تخلف انتخاب‌شده معتبر نیست.";
            return false;
        }

        var platePart1 = PersianPlateHelper.NormalizeSectionQuery(request.Part1);
        var plateLetter = PersianPlateHelper.NormalizeSectionQuery(request.Letter);
        var platePart2 = PersianPlateHelper.NormalizeSectionQuery(request.Part2);
        var platePart3 = PersianPlateHelper.NormalizeSectionQuery(request.Part3);
        var hasPlateSections =
            platePart1.Length > 0 ||
            plateLetter.Length > 0 ||
            platePart2.Length > 0 ||
            platePart3.Length > 0;
        var plateTokens = hasPlateSections
            ? Array.Empty<string>()
            : PersianPlateHelper.BuildSearchTokens(request.Plate);

        var sort = "timestamp";
        if (!string.IsNullOrWhiteSpace(request.Sort) &&
            SortAliases.TryGetValue(request.Sort.Trim(), out var mappedSort))
        {
            sort = mappedSort;
        }

        var direction = request.SortDir?.Trim().ToLowerInvariant();
        var descending = direction switch
        {
            "asc" or "ascending" => false,
            "desc" or "descending" => true,
            _ => sort == "timestamp"
        };

        var allowedPageSizes = _options.GetNormalizedPageSizes();
        var defaultPageSize = _options.GetNormalizedDefaultPageSize();
        var pageSize = request.PageSize is int requestedPageSize &&
                       allowedPageSizes.Contains(requestedPageSize)
            ? requestedPageSize
            : defaultPageSize;

        var page = request.Page is int requestedPage && requestedPage > 0 ? requestedPage : 1;

        var filter = new VehicleReportFilter
        {
            FromInclusive = fromInclusive,
            ToExclusive = toExclusive,
            FromDateJalali = fromDate,
            ToDateJalali = toDate,
            FromTimeText = fromTimeText,
            ToTimeText = toTimeText,
            PlateRaw = hasPlateSections || string.IsNullOrWhiteSpace(request.Plate)
                ? null
                : request.Plate.Trim(),
            PlateSearchTokens = plateTokens,
            Part1 = platePart1,
            Letter = plateLetter,
            Part2 = platePart2,
            Part3 = platePart3,
            MinGrossWeight = minGross,
            MaxGrossWeight = maxGross,
            MinAllowedWeight = minAllowed,
            MaxAllowedWeight = maxAllowed,
            MinOverWeight = minOver,
            MaxOverWeight = maxOver,
            MinSpeed = minSpeed,
            MaxSpeed = maxSpeed,
            MinAxleCount = minAxles,
            MaxAxleCount = maxAxles,
            CrimeCodeTokens = crimeTokens,
            ViolationStatus = violationStatus,
            LineId = request.LineId is > 0 ? request.LineId : null
        };

        parameters = new VehicleReportQueryParameters
        {
            Filter = filter,
            Sort = sort,
            Descending = descending,
            Page = page,
            PageSize = pageSize
        };

        return true;
    }

    private static string? FirstNonEmpty(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) ? first : !string.IsNullOrWhiteSpace(second) ? second : null;

    private static bool TryParseBound(
        string? dateInput,
        string? timeInput,
        string boundLabel,
        out JalaliDateParts? date,
        out TimeOnly? time,
        out bool hasSeconds,
        out string? timeText,
        out string? error)
    {
        date = null;
        time = null;
        hasSeconds = false;
        timeText = null;
        error = null;

        string? inlineTime = null;
        if (!string.IsNullOrWhiteSpace(dateInput))
        {
            if (!PersianDateHelper.TrySplitDateAndTime(dateInput, out var datePart, out inlineTime) ||
                !PersianDateHelper.TryParseDate(datePart, out var parsedDate))
            {
                error = boundLabel == "شروع"
                    ? "تاریخ شروع نامعتبر است. قالب صحیح: ۱۴۰۵/۰۸/۱۱"
                    : "تاریخ پایان نامعتبر است. قالب صحیح: ۱۴۰۵/۰۸/۱۱";
                return false;
            }

            date = parsedDate;
        }

        var effectiveTime = string.IsNullOrWhiteSpace(timeInput) ? inlineTime : timeInput;
        if (!string.IsNullOrWhiteSpace(effectiveTime))
        {
            if (!date.HasValue)
            {
                error = boundLabel == "شروع"
                    ? "برای ساعت شروع، تاریخ شروع را نیز وارد کنید."
                    : "برای ساعت پایان، تاریخ پایان را نیز وارد کنید.";
                return false;
            }

            if (!PersianDateHelper.TryParseTime(effectiveTime, out var parsedTime, out var parsedHasSeconds))
            {
                error = boundLabel == "شروع"
                    ? "ساعت شروع نامعتبر است. قالب صحیح: HH:mm"
                    : "ساعت پایان نامعتبر است. قالب صحیح: HH:mm";
                return false;
            }

            time = parsedTime;
            hasSeconds = parsedHasSeconds;
            timeText = effectiveTime.Trim();
        }

        return true;
    }

    private static bool TryParseOptionalDouble(
        string? raw,
        string label,
        out double? value,
        out string? error)
    {
        value = null;
        error = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var normalized = PersianPlateHelper.NormalizeDigitsToAscii(raw.Trim());
        normalized = normalized
            .Replace("\u066C", string.Empty)
            .Replace("\u066B", ".")
            .Replace(",", string.Empty)
            .Replace(" ", string.Empty)
            .Replace("\t", string.Empty);

        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
            double.IsNaN(parsed) ||
            double.IsInfinity(parsed))
        {
            error = $"{label} نامعتبر است.";
            return false;
        }

        if (parsed < 0)
        {
            error = $"{label} نمی‌تواند منفی باشد.";
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryParseOptionalInt(
        string? raw,
        string label,
        out int? value,
        out string? error)
    {
        value = null;
        error = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var normalized = PersianPlateHelper.NormalizeDigitsToAscii(raw.Trim())
            .Replace("\u066C", string.Empty)
            .Replace(",", string.Empty)
            .Replace(" ", string.Empty)
            .Replace("\t", string.Empty);

        if (!int.TryParse(normalized, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            error = $"{label} نامعتبر است.";
            return false;
        }

        if (parsed < 0)
        {
            error = $"{label} نمی‌تواند منفی باشد.";
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool ValidateRange(double? min, double? max, string label, out string? error)
    {
        error = null;
        if (min.HasValue && max.HasValue && min.Value > max.Value)
        {
            error = $"حداقل {label} نباید بیشتر از حداکثر آن باشد.";
            return false;
        }

        return true;
    }

    private static bool ValidateRange(int? min, int? max, string label, out string? error)
    {
        error = null;
        if (min.HasValue && max.HasValue && min.Value > max.Value)
        {
            error = $"حداقل {label} نباید بیشتر از حداکثر آن باشد.";
            return false;
        }

        return true;
    }

    private static bool TryParseViolationStatus(string? raw, out ViolationStatusFilter status)
    {
        status = ViolationStatusFilter.All;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        switch (raw.Trim().ToLowerInvariant())
        {
            case "all":
                status = ViolationStatusFilter.All;
                return true;
            case "none":
            case "healthy":
            case "no":
                status = ViolationStatusFilter.None;
                return true;
            case "speed":
            case "speedonly":
                status = ViolationStatusFilter.Speed;
                return true;
            case "weight":
            case "weightonly":
                status = ViolationStatusFilter.Weight;
                return true;
            case "both":
                status = ViolationStatusFilter.Both;
                return true;
            default:
                return false;
        }
    }
}
