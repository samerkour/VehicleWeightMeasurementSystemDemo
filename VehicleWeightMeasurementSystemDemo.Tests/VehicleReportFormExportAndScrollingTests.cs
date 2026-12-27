using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using VehicleWeightMeasurementSystemDemo;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Abstractions;
using VehicleWeightMeasurementSystemDemo.Controls;
using VehicleWeightMeasurementSystemDemo.Domain.Entities;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using VehicleWeightMeasurementSystemDemo.Infrastructure.Persistence;
using VehicleWeightMeasurementSystemDemo.Reports;
using Xunit;

namespace VehicleWeightMeasurementSystemDemo.Tests;

public class VehicleReportFormExportAndScrollingTests
{
    private const string RawStoredPlate = "\u200F۵۸ ایران ۳۶۲ ص ۴۴";

    [Fact]
    public void ToDataTable_ExportsExactRawDatabasePlateNumberWithoutDisplayFormatting()
    {
        RunOnSta(() =>
        {
            using var form = CreateForm();
            var timestamp = new DateTime(2026, 12, 27, 10, 30, 15);
            var plates = new[]
            {
                RawStoredPlate,
                "۰۰ ایران ۰۰۷ ب ۰۸",
                "\u200F۶۸/ايران/١١٤/ع/٩٨",
                "68ایران114ع98"
            };

            var rows = plates.Select((plate, index) => new VehicleReportDto
            {
                Id = index + 1,
                Timestamp = timestamp.AddMinutes(index),
                PlateNumber = plate,
                LineName = "Line1",
                Speed = 60 + index,
                TotalWeight = 10000 + index,
                AxleCount = 2 + index,
                AxleWeight1 = 4000 + index
            }).ToList();

            DataTable table = form.ToDataTable(rows);

            Assert.Equal(typeof(string), table.Columns["شماره پلاک"]!.DataType);
            Assert.Equal(23, table.Columns.Count);
            Assert.Equal("ردیف", table.Columns[0].ColumnName);
            Assert.Equal("شماره پلاک", table.Columns[2].ColumnName);
            Assert.Equal("تاریخ و زمان", table.Columns[22].ColumnName);

            for (int index = 0; index < rows.Count; index++)
            {
                // Export must preserve the database value exactly; display formatting is separate.
                Assert.Equal(rows[index].PlateNumber, table.Rows[index]["شماره پلاک"]);
                Assert.NotEqual(rows[index].PlateNumberDisplay, table.Rows[index]["شماره پلاک"]);
                Assert.Equal(rows[index].Id.ToString(), table.Rows[index]["ردیف"]);
                Assert.Equal(rows[index].Speed?.ToString(), table.Rows[index]["سرعت"]);
                Assert.Equal(rows[index].LineName, table.Rows[index]["خط"]);
                Assert.Equal(rows[index].AxleCount?.ToString(), table.Rows[index]["تعداد محور"]);
                Assert.Equal(rows[index].AxleWeight1?.ToString(), table.Rows[index]["وزن محور ۱ (kg)"]);
                Assert.Equal(rows[index].TotalWeight?.ToString(), table.Rows[index]["وزن کل (kg)"]);
                Assert.Equal(
                    rows[index].Timestamp.ToString(
                        "yyyy/MM/dd HH:mm:ss",
                        new System.Globalization.CultureInfo("fa-IR")),
                    table.Rows[index]["تاریخ و زمان"]);
            }

            var names = new[] { "NULL", "\u200F۶۸ ایران ۱۱۴ ع ۹۸" };
            var nullRows = new List<VehicleReportDto>
            {
                new() { Id = 1, Timestamp = timestamp, PlateNumber = null!, LineName = "Line1" },
                new() { Id = 2, Timestamp = timestamp, PlateNumber = names[1], LineName = "Line1" }
            };
            DataTable nullTable = form.ToDataTable(nullRows);
            Assert.Equal(string.Empty, nullTable.Rows[0]["شماره پلاک"]);
            Assert.Equal(names[1], nullTable.Rows[1]["شماره پلاک"]);
        });
    }

    [Fact]
    public void CreateExportWorksheet_WritesExactRawPlateAsTextCellAndPreservesOtherColumns()
    {
        RunOnSta(() =>
        {
            using var form = CreateForm();
            var timestamp = new DateTime(2026, 12, 27, 10, 30, 15);
            var rows = new List<VehicleReportDto>
            {
                new()
                {
                    Id = 7,
                    Timestamp = timestamp,
                    PlateNumber = RawStoredPlate,
                    LineName = "Line7",
                    Speed = 84.5,
                    TotalWeight = 12345,
                    AxleCount = 4,
                    AxleWeight1 = 4500.25
                },
                new()
                {
                    Id = 8,
                    Timestamp = timestamp.AddMinutes(1),
                    PlateNumber = "۰۰۹ ایران ۰۰۱ ب ۰۸",
                    LineName = "Line8",
                    Speed = 70,
                    TotalWeight = 23456,
                    AxleCount = 3,
                    AxleWeight1 = 5600.5
                },
                new()
                {
                    Id = 9,
                    Timestamp = timestamp.AddMinutes(2),
                    PlateNumber = "\u200F٦٨/ايران/١١٤/ي/٩٨",
                    LineName = "Line9",
                    Speed = 65,
                    TotalWeight = 18000,
                    AxleCount = 2,
                    AxleWeight1 = 3900
                },
                new()
                {
                    Id = 10,
                    Timestamp = timestamp.AddMinutes(3),
                    PlateNumber = null!,
                    LineName = "Line10",
                    Speed = 50,
                    TotalWeight = 15000,
                    AxleCount = 2,
                    AxleWeight1 = 3500
                }
            };

            DataTable table = form.ToDataTable(rows);
            byte[] bytes;
            using (var workbook = new XLWorkbook())
            {
                IXLWorksheet worksheet = VehicleReportForm.CreateExportWorksheet(workbook, table);
                Assert.Equal("خودروها", worksheet.Name);
                using var stream = new MemoryStream();
                workbook.SaveAs(stream);
                bytes = stream.ToArray();
            }

            using var reopened = new XLWorkbook(new MemoryStream(bytes));
            IXLWorksheet sheet = reopened.Worksheet("خودروها");
            Assert.Equal("شماره پلاک", sheet.Cell(1, 3).GetString());

            for (int index = 0; index < rows.Count; index++)
            {
                int excelRow = index + 2;
                IXLCell plateCell = sheet.Cell(excelRow, 3);
                Assert.Equal(rows[index].PlateNumber ?? string.Empty, plateCell.GetString());
                Assert.Equal("@", plateCell.Style.NumberFormat.Format);
                if (!string.IsNullOrEmpty(rows[index].PlateNumber))
                {
                    Assert.Equal(XLDataType.Text, plateCell.DataType);
                }

                Assert.Equal(rows[index].Id.ToString(), sheet.Cell(excelRow, 1).GetString());
                Assert.Equal(rows[index].Speed?.ToString(), sheet.Cell(excelRow, 4).GetString());
                Assert.Equal(rows[index].LineName, sheet.Cell(excelRow, 5).GetString());
                Assert.Equal(rows[index].AxleCount?.ToString(), sheet.Cell(excelRow, 6).GetString());
                Assert.Equal(rows[index].AxleWeight1?.ToString(), sheet.Cell(excelRow, 7).GetString());
                Assert.Equal(rows[index].TotalWeight?.ToString(), sheet.Cell(excelRow, 17).GetString());
            }
        });
    }

    [Fact]
    public void VehicleReportForm_GridFillsSpaceBetweenFiltersAndPagerWithWorkingScrollBars()
    {
        RunOnSta(() =>
        {
            var options = CreateOptions();
            var now = DateTime.Now;
            using (var context = new AppDbContext(options))
            {
                context.Database.EnsureCreated();
                for (int index = 0; index < 60; index++)
                {
                    context.Vehicles.Add(NewVehicle(now.AddMinutes(-index), $"TEST-{index:000}"));
                }
                context.SaveChanges();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));
            using var form = new VehicleReportForm(repository, new StubPlateRecognitionService());
            form.Show();
            Application.DoEvents();

            var grid = Assert.IsType<DataGridView>(form.Controls.Find("dgvVehicles", true).Single());
            var pager = Assert.IsType<Panel>(form.Controls.Find("_pager", true).Single());
            var filters = Assert.IsType<GroupBox>(form.Controls.Find("grpFilters", true).Single());
            var search = Assert.IsType<Button>(form.Controls.Find("btnSearch", true).Single());

            search.PerformClick();
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (grid.Rows.Count == 0 && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Application.DoEvents();

            Assert.Equal(50, grid.Rows.Count);
            Assert.Equal(DockStyle.Fill, grid.Dock);
            Assert.Equal(ScrollBars.Both, grid.ScrollBars);
            Assert.Equal(DataGridViewAutoSizeColumnsMode.None, grid.AutoSizeColumnsMode);
            Assert.True(
                grid.Columns.Cast<DataGridViewColumn>().Sum(column => column.Width) > grid.ClientSize.Width,
                "The wide report grid must require horizontal scrolling.");

            AssertGridDoesNotOverlapDockedControls(grid, filters, pager);
            AssertScrollBarsVisibleWithinGrid(grid);
            Assert.True(grid.Rows.Count > grid.DisplayedRowCount(false),
                "The loaded page must be taller than the viewport so vertical scrolling is needed.");

            var verticalScrollBar = Assert.IsType<VScrollBar>(
                grid.Controls.Cast<Control>().Single(control => control is VScrollBar));
            Assert.True(verticalScrollBar.Visible);
            Assert.True(verticalScrollBar.Height > 0);
            Assert.True(verticalScrollBar.Bottom <= grid.ClientSize.Height);

            int lastRowIndex = grid.Rows.Count - 1;
            grid.FirstDisplayedScrollingRowIndex = lastRowIndex;
            Application.DoEvents();
            Assert.True(grid.Rows[lastRowIndex].Displayed, "The last row should be reachable by vertical scrolling.");

            var horizontalScrollBar = Assert.IsType<HScrollBar>(
                grid.Controls.Cast<Control>().Single(control => control is HScrollBar));
            Assert.True(horizontalScrollBar.Visible);
            Assert.True(horizontalScrollBar.Width > 0);
            Assert.True(horizontalScrollBar.Right <= grid.ClientSize.Width);
            Assert.True(horizontalScrollBar.Maximum > horizontalScrollBar.LargeChange);

            grid.FirstDisplayedScrollingColumnIndex = grid.Columns.Count - 1;
            Application.DoEvents();
            Assert.True(grid.HorizontalScrollingOffset > 0,
                "The grid should scroll horizontally to reach the last columns.");

            // Keep the fill layout and scrollbars usable after resizing the form as well.
            form.Size = new Size(920, 640);
            Application.DoEvents();
            Application.DoEvents();

            Assert.True(grid.Height > 100, $"Grid height was too small after resize: {grid.Bounds}");
            AssertGridDoesNotOverlapDockedControls(grid, filters, pager);
            AssertScrollBarsVisibleWithinGrid(grid);
            Assert.True(grid.DisplayedRowCount(false) > 0);
            Assert.True(grid.HorizontalScrollingOffset >= 0);

            form.Close();
        });
    }

    private static void AssertGridDoesNotOverlapDockedControls(
        DataGridView grid, GroupBox filters, Panel pager)
    {
        Assert.False(grid.Bounds.IntersectsWith(filters.Bounds),
            $"Grid {grid.Bounds} overlaps filters {filters.Bounds}.");
        Assert.False(grid.Bounds.IntersectsWith(pager.Bounds),
            $"Grid {grid.Bounds} overlaps pager {pager.Bounds}.");
        Assert.True(grid.Top >= filters.Bottom,
            $"Grid top {grid.Top} should not be behind filters bottom {filters.Bottom}.");
        Assert.True(grid.Bottom <= pager.Top,
            $"Grid bottom {grid.Bottom} should stay above pager top {pager.Top}.");
    }

    private static void AssertScrollBarsVisibleWithinGrid(DataGridView grid)
    {
        var vertical = Assert.IsType<VScrollBar>(
            grid.Controls.Cast<Control>().Single(control => control is VScrollBar));
        var horizontal = Assert.IsType<HScrollBar>(
            grid.Controls.Cast<Control>().Single(control => control is HScrollBar));

        Assert.True(vertical.Visible);
        Assert.True(horizontal.Visible);
        Assert.True(vertical.Left >= 0 && vertical.Right <= grid.ClientSize.Width &&
                    vertical.Top >= 0 && vertical.Bottom <= grid.ClientSize.Height,
            $"Vertical scrollbar {vertical.Bounds} is outside grid {grid.ClientSize}.");
        Assert.True(horizontal.Left >= 0 && horizontal.Right <= grid.ClientSize.Width &&
                    horizontal.Top >= 0 && horizontal.Bottom <= grid.ClientSize.Height,
            $"Horizontal scrollbar {horizontal.Bounds} is outside grid {grid.ClientSize}.");
    }

    private VehicleReportForm CreateForm()
    {
        var options = CreateOptions();
        using (var context = new AppDbContext(options))
        {
            context.Database.EnsureCreated();
            context.SaveChanges();
        }

        var repository = new SqlRepository(new TestDbContextFactory(options));
        return new VehicleReportForm(repository, new StubPlateRecognitionService());
    }

    private static VehicleEntity NewVehicle(DateTime timestamp, string? plate) => new()
    {
        Timestamp = timestamp,
        PlateNumber = plate,
        LineId = 1,
        Speed = 60,
        TotalWeight = 10000,
        TotalOverWeight = 0,
        MaxAllowedWeightForClass = 44000,
        MaxAllowedSpeedForClass = 110
    };

    private static DbContextOptions<AppDbContext> CreateOptions()
    {
        return new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ReportExportScroll_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext? previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "STA test timed out.");
        if (failure != null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TestDbContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public TestDbContextFactory(DbContextOptions<AppDbContext> options) => _options = options;

        public AppDbContext CreateDbContext() => new(_options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }

    private sealed class StubPlateRecognitionService : IPlateRecognitionService
    {
        public bool AddCamera(PictureBox preview) => false;

        public PlateResultDto Extract(string imagePath, byte camIndex = 0) => new();
    }
}
