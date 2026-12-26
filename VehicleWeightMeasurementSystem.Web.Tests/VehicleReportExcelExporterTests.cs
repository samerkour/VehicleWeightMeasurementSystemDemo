using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;
using VehicleWeightMeasurementSystem.Web.Services;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleReportExcelExporterTests
{
    private static readonly string[] ExpectedHeaders =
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

    [Fact]
    public void Build_AddsSpeedLimitColumnNextToActualSpeedWithNumericValues()
    {
        var exporter = new VehicleReportExcelExporter();
        var rows = new List<VehicleReportRow>
        {
            new()
            {
                Id = 1,
                Timestamp = new DateTime(2026, 12, 26, 10, 0, 0),
                TimestampJalali = "۱۴۰۵/۱۰/۰۵ ۱۰:۰۰:۰۰",
                PlateNumber = "\u200F۵۸ ایران ۳۶۲ ص ۴۴",
                PlateDisplay = PersianPlateHelper.NormalizeDisplay("\u200F۵۸ ایران ۳۶۲ ص ۴۴"),
                LineName = "خط اول",
                Speed = 84.5,
                SpeedLimit = 110,
                AverageSpeed = 80.25,
                GrossWeight = 12500,
                AllowedWeight = 12000,
                OverWeight = 500,
                AxleCount = 2,
                VehicleClass = 3,
                CrimeCodes = "2056",
                ViolationStatus = "speed"
            },
            new()
            {
                Id = 2,
                Timestamp = new DateTime(2026, 12, 26, 10, 5, 0),
                TimestampJalali = "۱۴۰۵/۱۰/۰۵ ۱۰:۰۵:۰۰",
                PlateNumber = "\u200F۶۸ ایران ۱۱۴ ع ۹۸",
                PlateDisplay = PersianPlateHelper.NormalizeDisplay("\u200F۶۸ ایران ۱۱۴ ع ۹۸"),
                LineName = "خط دوم",
                Speed = 60,
                SpeedLimit = 80,
                AverageSpeed = 58.5,
                GrossWeight = 10000,
                AllowedWeight = 10000,
                OverWeight = 0,
                AxleCount = 3,
                VehicleClass = 2,
                CrimeCodes = string.Empty,
                ViolationStatus = "none"
            }
        };
        var parameters = new VehicleReportQueryParameters
        {
            Filter = new VehicleReportFilter(),
            Sort = "timestamp",
            Descending = true,
            Page = 1,
            PageSize = 25
        };

        var bytes = exporter.Build(
            rows,
            parameters,
            new DateTime(2026, 12, 26, 12, 0, 0),
            "Asia/Tehran",
            CancellationToken.None);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var worksheet = workbook.Worksheet("گزارش خودروها");
        Assert.True(worksheet.RightToLeft);

        var headers = Enumerable.Range(1, ExpectedHeaders.Length)
            .Select(column => worksheet.Cell(1, column).GetString())
            .ToArray();
        Assert.Equal(ExpectedHeaders, headers);
        Assert.Equal("سرعت (km/h)", worksheet.Cell(1, 5).GetString());
        Assert.Equal("سرعت مجاز", worksheet.Cell(1, 6).GetString());
        Assert.Equal("سرعت میانگین (km/h)", worksheet.Cell(1, 7).GetString());

        Assert.Equal(84.5, worksheet.Cell(2, 5).GetDouble(), 3);
        Assert.Equal(110, worksheet.Cell(2, 6).GetDouble(), 3);
        Assert.Equal(80.25, worksheet.Cell(2, 7).GetDouble(), 3);
        Assert.Equal(60, worksheet.Cell(3, 5).GetDouble(), 3);
        Assert.Equal(80, worksheet.Cell(3, 6).GetDouble(), 3);
        Assert.NotEqual(worksheet.Cell(2, 5).GetDouble(), worksheet.Cell(2, 6).GetDouble());

        Assert.Equal(XLDataType.Number, worksheet.Cell(2, 6).DataType);
        Assert.Equal("0", worksheet.Cell(2, 6).Style.NumberFormat.Format);
        Assert.Equal("0.0", worksheet.Cell(2, 5).Style.NumberFormat.Format);
        Assert.Equal("0.0", worksheet.Cell(2, 7).Style.NumberFormat.Format);
        Assert.Equal("#,##0", worksheet.Cell(2, 8).Style.NumberFormat.Format);
        Assert.Equal("0", worksheet.Cell(2, 11).Style.NumberFormat.Format);
        Assert.Equal("\u200F۵۸ ایران ۳۶۲ ص ۴۴", worksheet.Cell(2, 3).GetString());
        Assert.Equal(
            XLAlignmentReadingOrderValues.LeftToRight,
            worksheet.Cell(2, 3).Style.Alignment.ReadingOrder);
        Assert.Equal("\u200F۶۸ ایران ۱۱۴ ع ۹۸", worksheet.Cell(3, 3).GetString());
        Assert.Equal(XLDataType.Text, worksheet.Cell(2, 3).DataType);
        Assert.Equal(XLDataType.Text, worksheet.Cell(3, 3).DataType);
        Assert.Equal("@", worksheet.Cell(2, 3).Style.NumberFormat.Format);
        Assert.Equal("@", worksheet.Cell(3, 3).Style.NumberFormat.Format);
        Assert.NotNull(workbook.Worksheet("اطلاعات گزارش"));
    }

    [Fact]
    public void Build_ExportsExactRawDatabasePlateNumberAsTextWithoutFormattingOrFallback()
    {
        var rows = new List<VehicleReportRow>
        {
            new() { Id = 1, PlateNumber = "\u200F۵۸ ایران ۱۱۴ ع ۹۸", PlateDisplay = "۵۸ ایران ۹۸ ع ۱۱۴" },
            new() { Id = 2, PlateNumber = "08 ایران 007 ب 09" },
            new() { Id = 3, PlateNumber = "۱۲ایران۳۴۵ب۶۷" },
            new() { Id = 4, PlateNumber = "\u200F۶۸/ايران/١١٤/ع/٩٨" },
            new() { Id = 5, PlateNumber = "۵۸ ایران ۴۴ ص ۳۶۲" },
            new() { Id = 6, PlateNumber = "۶۸ ایران ۱۱۴ ع ۹۸" },
            new() { Id = 7, PlateNumber = "۶۸ ایران" },
            new() { Id = 8, PlateNumber = string.Empty },
            new() { Id = 9, PlateNumber = null, PlateDisplay = "۶۸ ایران ۱۱۴ ع ۹۸" },
            new() { Id = 10, PlateNumber = "68ایران114ع98" },
            new() { Id = 11, PlateNumber = "009ایران001ب08" }
        };
        var expected = new[]
        {
            "\u200F۵۸ ایران ۱۱۴ ع ۹۸",
            "08 ایران 007 ب 09",
            "۱۲ایران۳۴۵ب۶۷",
            "\u200F۶۸/ايران/١١٤/ع/٩٨",
            "۵۸ ایران ۴۴ ص ۳۶۲",
            "۶۸ ایران ۱۱۴ ع ۹۸",
            "۶۸ ایران",
            string.Empty,
            string.Empty,
            "68ایران114ع98",
            "009ایران001ب08"
        };
        var parameters = new VehicleReportQueryParameters
        {
            Filter = new VehicleReportFilter(),
            Sort = "timestamp",
            Descending = true,
            Page = 1,
            PageSize = 25
        };

        var bytes = new VehicleReportExcelExporter().Build(
            rows,
            parameters,
            new DateTime(2026, 12, 26, 12, 0, 0),
            "Asia/Tehran",
            CancellationToken.None);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var worksheet = workbook.Worksheet("گزارش خودروها");
        Assert.Equal("پلاک خودرو", worksheet.Cell(1, 3).GetString());

        for (var index = 0; index < expected.Length; index++)
        {
            var cell = worksheet.Cell(index + 2, 3);
            Assert.Equal(rows[index].PlateNumber ?? string.Empty, expected[index]);
            Assert.Equal(expected[index], cell.GetString());
            Assert.Equal("@", cell.Style.NumberFormat.Format);
            if (expected[index].Length > 0)
            {
                Assert.Equal(XLDataType.Text, cell.DataType);
            }
            else
            {
                Assert.True(cell.IsEmpty());
            }
        }
    }

    [Fact]
    public async Task ExportWorkbook_ContainsEveryFilteredRecordAcrossPagesWithAuthoritativeSpeedLimit()
    {
        using var database = new SqliteReportDatabase();
        var start = new DateTime(2026, 3, 1, 8, 0, 0);
        var vehicles = new List<VehicleRecord>();
        for (var index = 1; index <= 30; index++)
        {
            vehicles.Add(new VehicleRecord
            {
                Id = 1000 + index,
                Timestamp = start.AddMinutes(index),
                PlateNumber = "\u200F۵۸ ایران ۳۶۲ ص ۴۴",
                LineId = 7,
                Speed = 40 + index,
                AverageSpeed = 35 + index,
                MaxAllowedSpeedForClass = index % 2 == 0 ? 100 : 80,
                TotalWeight = 11000,
                MaxAllowedWeightForClass = 10000,
                TotalOverWeight = 1000
            });
        }

        vehicles.Add(new VehicleRecord
        {
            Id = 2000,
            Timestamp = start.AddMinutes(5),
            PlateNumber = "\u200F۵۸ ایران ۳۶۲ ص ۴۴",
            LineId = 8,
            Speed = 250,
            MaxAllowedSpeedForClass = 180,
            TotalWeight = 11000,
            MaxAllowedWeightForClass = 10000,
            TotalOverWeight = 1000
        });
        vehicles.Add(new VehicleRecord
        {
            Id = 2001,
            Timestamp = start.AddDays(1),
            PlateNumber = "\u200F۵۸ ایران ۳۶۲ ص ۴۴",
            LineId = 7,
            Speed = 250,
            MaxAllowedSpeedForClass = 180,
            TotalWeight = 11000,
            MaxAllowedWeightForClass = 10000,
            TotalOverWeight = 1000
        });
        database.Seed(vehicles);

        var query = new VehicleReportQuery(
            database,
            Options.Create(new ViolationCodeOptions()),
            Options.Create(new ReportingOptions()));
        var parameters = new VehicleReportQueryParameters
        {
            Filter = new VehicleReportFilter
            {
                FromInclusive = start,
                ToExclusive = start.AddDays(1),
                LineId = 7,
                Part1 = "58",
                Letter = "ص",
                Part2 = "362",
                Part3 = "44"
            },
            Sort = "timestamp",
            Descending = false,
            Page = 1,
            PageSize = 25
        };

        var firstPage = await query.SearchAsync(parameters, CancellationToken.None);
        Assert.Equal(30, firstPage.TotalCount);
        Assert.Equal(25, firstPage.Items.Count);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(41, firstPage.Items[0].Speed);
        Assert.Equal(80, firstPage.Items[0].SpeedLimit);

        var exportRows = await query.GetExportRowsAsync(parameters, CancellationToken.None);
        Assert.Equal(30, exportRows.Count);
        Assert.All(exportRows, row => Assert.Equal("۵۸ ایران ۳۶۲ ص ۴۴", row.PlateDisplay));

        var exporter = new VehicleReportExcelExporter();
        var bytes = exporter.Build(
            exportRows,
            parameters,
            new DateTime(2026, 3, 1, 12, 0, 0),
            "Asia/Tehran",
            CancellationToken.None);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var worksheet = workbook.Worksheet("گزارش خودروها");
        Assert.Equal("سرعت مجاز", worksheet.Cell(1, 6).GetString());
        Assert.Equal(31, worksheet.LastRowUsed()!.RowNumber());

        for (var index = 0; index < exportRows.Count; index++)
        {
            var row = exportRows[index];
            var excelRow = index + 2;
            Assert.Equal(row.Speed!.Value, worksheet.Cell(excelRow, 5).GetDouble(), 3);
            Assert.Equal(row.SpeedLimit!.Value, worksheet.Cell(excelRow, 6).GetDouble(), 3);
            Assert.Equal(row.PlateNumber, worksheet.Cell(excelRow, 3).GetString());
            Assert.Equal(XLDataType.Text, worksheet.Cell(excelRow, 3).DataType);
            Assert.Equal("@", worksheet.Cell(excelRow, 3).Style.NumberFormat.Format);
            Assert.Equal(XLDataType.Number, worksheet.Cell(excelRow, 6).DataType);
            Assert.Equal("0", worksheet.Cell(excelRow, 6).Style.NumberFormat.Format);
        }

        Assert.Equal(80, worksheet.Cell(2, 6).GetDouble(), 3);
        Assert.Equal(100, worksheet.Cell(3, 6).GetDouble(), 3);
    }

    private sealed class SqliteReportDatabase : IDbContextFactory<MonitoringDbContext>, IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<MonitoringDbContext> _options;

        public SqliteReportDatabase()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _options = new DbContextOptionsBuilder<MonitoringDbContext>()
                .UseSqlite(_connection)
                .Options;

            using var context = CreateDbContext();
            context.Database.EnsureCreated();
        }

        public void Seed(IEnumerable<VehicleRecord> vehicles)
        {
            using var context = CreateDbContext();
            context.Vehicles.AddRange(vehicles);
            context.SaveChanges();
        }

        public MonitoringDbContext CreateDbContext() => new(_options);

        public Task<MonitoringDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());

        public void Dispose()
        {
            _connection.Dispose();
        }
    }
}
