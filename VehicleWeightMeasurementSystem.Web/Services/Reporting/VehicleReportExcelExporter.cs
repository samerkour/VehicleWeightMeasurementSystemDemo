using System.Globalization;
using ClosedXML.Excel;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

public interface IVehicleReportExcelExporter
{
    byte[] Build(
        IReadOnlyList<VehicleReportRow> rows,
        VehicleReportQueryParameters parameters,
        DateTime generatedLocal,
        string timeZoneLabel,
        CancellationToken cancellationToken);
}

/// <summary>
/// Builds a real .xlsx workbook with ClosedXML from all filtered/sorted rows.
/// The first worksheet contains the report table (Persian headers, RTL sheet,
/// formatted numbers and violation highlighting); the second documents the
/// applied filters and generation time.
/// </summary>
public sealed class VehicleReportExcelExporter : IVehicleReportExcelExporter
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly string[] Headers =
    {
        "ردیف",
        "زمان تشخیص",
        "پلاک خودرو",
        "خط عبوری",
        "سرعت (km/h)",
        "سرعت مجاز",
        "سرعت میانگین (km/h)",
        "وزن ناخالص (kg)",
        "وزن مجاز (kg)",
        "اضافه‌بار (kg)",
        "تعداد محور",
        "کلاس خودرو",
        "کدهای تخلف",
        "وضعیت تخلف"
    };

    private static readonly double[] ColumnWidths =
    {
        8, 22, 24, 18, 13, 13, 17, 16, 15, 14, 12, 12, 18, 16
    };

    public byte[] Build(
        IReadOnlyList<VehicleReportRow> rows,
        VehicleReportQueryParameters parameters,
        DateTime generatedLocal,
        string timeZoneLabel,
        CancellationToken cancellationToken)
    {
        using var workbook = new XLWorkbook();
        BuildResultsSheet(workbook, rows, cancellationToken);
        BuildInfoSheet(workbook, rows, parameters, generatedLocal, timeZoneLabel);

        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static string ContentType => ExcelContentType;

    private static void BuildResultsSheet(
        XLWorkbook workbook,
        IReadOnlyList<VehicleReportRow> rows,
        CancellationToken cancellationToken)
    {
        var ws = workbook.Worksheets.Add("گزارش خودروها");
        ws.RightToLeft = true;

        for (var column = 0; column < Headers.Length; column++)
        {
            ws.Cell(1, column + 1).Value = Headers[column];
        }

        var rowNumber = 2;
        foreach (var row in rows)
        {
            if ((rowNumber & 511) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ws.Cell(rowNumber, 1).Value = rowNumber - 1;
            ws.Cell(rowNumber, 2).Value = row.TimestampJalali;
            var plateCell = ws.Cell(rowNumber, 3);
            plateCell.Style.NumberFormat.Format = "@";
            plateCell.Style.Alignment.ReadingOrder = XLAlignmentReadingOrderValues.LeftToRight;
            if (!string.IsNullOrEmpty(row.PlateNumber))
            {
                plateCell.Value = row.PlateNumber;
            }
            ws.Cell(rowNumber, 4).Value = row.LineName ?? string.Empty;

            SetNullableNumber(ws.Cell(rowNumber, 5), row.Speed);
            SetNullableNumber(ws.Cell(rowNumber, 6), row.SpeedLimit);
            SetNullableNumber(ws.Cell(rowNumber, 7), row.AverageSpeed);
            SetNullableNumber(ws.Cell(rowNumber, 8), row.GrossWeight);
            SetNullableNumber(ws.Cell(rowNumber, 9), row.AllowedWeight);
            ws.Cell(rowNumber, 10).Value = row.OverWeight;
            SetNullableNumber(ws.Cell(rowNumber, 11), row.AxleCount);
            SetNullableNumber(ws.Cell(rowNumber, 12), row.VehicleClass);
            ws.Cell(rowNumber, 13).Value = row.CrimeCodes ?? string.Empty;
            ws.Cell(rowNumber, 14).Value = ViolationLabel(row.ViolationStatus);
            rowNumber++;
        }

        var lastRow = Math.Max(1, rowNumber - 1);
        var dataRange = ws.Range(1, 1, lastRow, Headers.Length);
        var table = dataRange.CreateTable("VehicleReportTable");
        table.Theme = XLTableTheme.TableStyleMedium2;
        table.ShowAutoFilter = true;

        ws.SheetView.FreezeRows(1);
        ws.Row(1).Height = 28;
        ws.Range(1, 1, 1, Headers.Length).Style
            .Font.SetBold()
            .Font.SetFontColor(XLColor.White)
            .Fill.SetBackgroundColor(XLColor.FromHtml("#1F3A5F"))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
            .Alignment.SetVertical(XLAlignmentVerticalValues.Center)
            .Alignment.SetWrapText(true);

        for (var column = 0; column < ColumnWidths.Length; column++)
        {
            ws.Column(column + 1).Width = ColumnWidths[column];
        }

        ws.Column(1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Column(2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Column(3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Column(11).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Column(12).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Column(13).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Column(14).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        if (lastRow >= 2)
        {
            ws.Range(2, 5, lastRow, 5).Style.NumberFormat.Format = "0.0";
            ws.Range(2, 6, lastRow, 6).Style.NumberFormat.Format = "0";
            ws.Range(2, 7, lastRow, 7).Style.NumberFormat.Format = "0.0";
            ws.Range(2, 8, lastRow, 10).Style.NumberFormat.Format = "#,##0";
            ws.Range(2, 11, lastRow, 12).Style.NumberFormat.Format = "0";
            ws.Range(2, 1, lastRow, 1).Style.NumberFormat.Format = "0";
        }

        if (rows.Count > 0)
        {
            for (var index = 0; index < rows.Count; index++)
            {
                ApplyStatusColor(ws.Cell(index + 2, 14), rows[index].ViolationStatus);
            }
        }
    }

    private static void BuildInfoSheet(
        XLWorkbook workbook,
        IReadOnlyList<VehicleReportRow> rows,
        VehicleReportQueryParameters parameters,
        DateTime generatedLocal,
        string timeZoneLabel)
    {
        var info = workbook.Worksheets.Add("اطلاعات گزارش");
        info.RightToLeft = true;
        info.Column(1).Width = 30;
        info.Column(2).Width = 85;

        info.Cell(1, 1).Value = "اطلاعات گزارش خودروها";
        info.Range(1, 1, 1, 2).Merge();
        info.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        info.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#1F3A5F");

        var infoRow = 3;
        AddInfoRow(info, ref infoRow, "تاریخ و زمان تولید گزارش",
            PersianDateHelper.FormatJalaliDateTime(generatedLocal, includeSeconds: true, persianDigits: true));
        AddInfoRow(info, ref infoRow, "منطقه زمانی گزارش", timeZoneLabel);
        AddInfoRow(info, ref infoRow, "تعداد رکوردهای خروجی",
            PersianDateHelper.ToPersianDigits(rows.Count.ToString("N0", CultureInfo.InvariantCulture)));
        AddInfoRow(info, ref infoRow, "بازه تاریخ و زمان", DescribeDateRange(parameters.Filter));
        AddInfoRow(info, ref infoRow, "مرتب‌سازی",
            $"{SortLabel(parameters.Sort)} — {(parameters.Descending ? "نزولی" : "صعودی")} (کلید یکتای دوم: شناسه رکورد)");

        if (!string.IsNullOrWhiteSpace(parameters.Filter.PlateRaw))
        {
            AddInfoRow(info, ref infoRow, "پلاک خودرو", parameters.Filter.PlateRaw);
        }

        if (parameters.Filter.LineId is int lineId)
        {
            AddInfoRow(info, ref infoRow, "شناسه خط عبوری",
                PersianDateHelper.ToPersianDigits(lineId.ToString(CultureInfo.InvariantCulture)));
        }

        AddRangeRow(info, ref infoRow, "وزن ناخالص (kg)",
            parameters.Filter.MinGrossWeight, parameters.Filter.MaxGrossWeight);
        AddRangeRow(info, ref infoRow, "وزن مجاز (kg)",
            parameters.Filter.MinAllowedWeight, parameters.Filter.MaxAllowedWeight);
        AddRangeRow(info, ref infoRow, "اضافه‌بار (kg)",
            parameters.Filter.MinOverWeight, parameters.Filter.MaxOverWeight);
        AddRangeRow(info, ref infoRow, "سرعت (km/h)",
            parameters.Filter.MinSpeed, parameters.Filter.MaxSpeed);
        AddRangeRow(info, ref infoRow, "تعداد محور",
            parameters.Filter.MinAxleCount, parameters.Filter.MaxAxleCount);

        if (parameters.Filter.CrimeCodeTokens.Count > 0)
        {
            AddInfoRow(info, ref infoRow, "کدهای تخلف",
                string.Join("، ", parameters.Filter.CrimeCodeTokens));
        }

        AddInfoRow(info, ref infoRow, "وضعیت تخلف",
            parameters.Filter.ViolationStatus switch
            {
                ViolationStatusFilter.None => "بدون تخلف",
                ViolationStatusFilter.Speed => "دارای تخلف سرعت",
                ViolationStatusFilter.Weight => "دارای تخلف وزن",
                ViolationStatusFilter.Both => "هر دو تخلف",
                _ => "همه"
            });

        AddInfoRow(info, ref infoRow, "ستون‌های وزنی پایگاه داده",
            "وزن ناخالص = TotalWeight، وزن مجاز = MaxAllowedWeightForClass، اضافه‌بار = TotalOverWeight. " +
            "در پایگاه داده فعلی ستون جداگانه‌ای برای وزن خالی یا وزن خالص وجود ندارد.");

        info.Range(3, 1, Math.Max(3, infoRow - 1), 2).Style.Border.SetBottomBorder(XLBorderStyleValues.Hair);
        info.Range(3, 1, Math.Max(3, infoRow - 1), 2).Style.Border.SetBottomBorderColor(XLColor.FromHtml("#D9E2F3"));
        info.Column(2).Style.Alignment.WrapText = true;
        info.Column(2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
    }

    private static void AddInfoRow(IXLWorksheet sheet, ref int row, string label, string value)
    {
        sheet.Cell(row, 1).Value = label;
        sheet.Cell(row, 1).Style.Font.SetBold();
        sheet.Cell(row, 2).Value = value;
        row++;
    }

    private static void AddRangeRow(
        IXLWorksheet sheet,
        ref int row,
        string label,
        double? min,
        double? max)
    {
        if (!min.HasValue && !max.HasValue)
        {
            AddInfoRow(sheet, ref row, label, "بدون محدودیت");
            return;
        }

        var minText = min.HasValue ? FormatNumber(min.Value) : "—";
        var maxText = max.HasValue ? FormatNumber(max.Value) : "—";
        AddInfoRow(sheet, ref row, label, $"از {minText} تا {maxText}");
    }

    private static void AddRangeRow(
        IXLWorksheet sheet,
        ref int row,
        string label,
        int? min,
        int? max)
    {
        if (!min.HasValue && !max.HasValue)
        {
            AddInfoRow(sheet, ref row, label, "بدون محدودیت");
            return;
        }

        var minText = min.HasValue
            ? PersianDateHelper.ToPersianDigits(min.Value.ToString("N0", CultureInfo.InvariantCulture))
            : "—";
        var maxText = max.HasValue
            ? PersianDateHelper.ToPersianDigits(max.Value.ToString("N0", CultureInfo.InvariantCulture))
            : "—";
        AddInfoRow(sheet, ref row, label, $"از {minText} تا {maxText}");
    }

    private static string DescribeDateRange(VehicleReportFilter filter)
    {
        var from = FormatBound(filter.FromDateJalali, filter.FromTimeText);
        var to = FormatBound(filter.ToDateJalali, filter.ToTimeText);

        if (from is null && to is null)
        {
            return "بدون محدودیت";
        }

        if (from is not null && to is not null)
        {
            return $"از {from} تا {to}";
        }

        return from is not null ? $"از {from}" : $"تا {to}";
    }

    private static string? FormatBound(JalaliDateParts? date, string? timeText)
    {
        if (!date.HasValue)
        {
            return null;
        }

        var dateText = PersianDateHelper.FormatJalaliDate(date.Value, persianDigits: true);
        if (string.IsNullOrWhiteSpace(timeText))
        {
            return $"{dateText} (کل روز)";
        }

        return $"{dateText} {PersianDateHelper.ToPersianDigits(timeText.Trim())}";
    }

    private static string FormatNumber(double value) =>
        PersianDateHelper.ToPersianDigits(value.ToString("N0", CultureInfo.InvariantCulture));

    private static string SortLabel(string sort) => sort switch
    {
        "timestamp" => "زمان تشخیص",
        "plate" => "پلاک خودرو",
        "line" => "خط عبوری",
        "speed" => "سرعت",
        "averageSpeed" => "سرعت میانگین",
        "grossWeight" => "وزن ناخالص",
        "allowedWeight" => "وزن مجاز",
        "overWeight" => "اضافه‌بار",
        "axleCount" => "تعداد محور",
        "vehicleClass" => "کلاس خودرو",
        "crimeCodes" => "کدهای تخلف",
        "violation" => "وضعیت تخلف",
        _ => "زمان تشخیص"
    };

    private static string ViolationLabel(string status) => status switch
    {
        "both" => "هر دو تخلف",
        "speed" => "تخلف سرعت",
        "weight" => "تخلف وزن",
        _ => "بدون تخلف"
    };

    private static void SetNullableNumber(IXLCell cell, double? value)
    {
        if (value.HasValue)
        {
            cell.Value = value.Value;
        }
    }

    private static void SetNullableNumber(IXLCell cell, int? value)
    {
        if (value.HasValue)
        {
            cell.Value = value.Value;
        }
    }

    private static void ApplyStatusColor(IXLCell cell, string status)
    {
        var (background, foreground) = status switch
        {
            "both" => ("#F3E8FF", "#6B21A8"),
            "speed" => ("#FEE2E2", "#991B1B"),
            "weight" => ("#FEF3C7", "#92400E"),
            _ => ("#DCFCE7", "#166534")
        };

        cell.Style.Fill.BackgroundColor = XLColor.FromHtml(background);
        cell.Style.Font.FontColor = XLColor.FromHtml(foreground);
        cell.Style.Font.Bold = true;
    }
}
