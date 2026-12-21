using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ModernPersianDateTimePicker;
using VehicleWeightMeasurementSystemDemo;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Abstractions;
using VehicleWeightMeasurementSystemDemo.Domain.Entities;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using VehicleWeightMeasurementSystemDemo.Infrastructure.Persistence;
using VehicleWeightMeasurementSystemDemo.Reports;
using Xunit;
using ModernPicker = ModernPersianDateTimePicker.ModernPersianDateTimePicker;

namespace VehicleWeightMeasurementSystemDemo.Tests
{
    /// <summary>
    /// Integration checks for the ModernPersianDateTimePicker controls used by
    /// <see cref="VehicleReportForm"/>, including Jalali/Gregorian conversion,
    /// time selection, range validation and SQL repository time filtering.
    /// </summary>
    public class ModernPersianDateTimePickerIntegrationTests
    {
        [Fact]
        public void PersianDateConverter_ConvertsJalaliToGregorianAndBack()
        {
            DateTime gregorian = PersianDateConverter.ToGregorian(1405, 9, 9, 14, 30);

            Assert.Equal(new DateTime(2026, 11, 30, 14, 30, 0), gregorian);
            Assert.Equal(DateTimeKind.Unspecified, gregorian.Kind);
            Assert.Equal((1405, 9, 9), PersianDateConverter.FromGregorian(gregorian));

            Assert.True(PersianDateConverter.TryParse("۱۴۰۵/۰۹/۰۹ ۱۴:۳۰", out DateTime parsed));
            Assert.Equal(gregorian, parsed);
            Assert.Equal("۱۴۰۵/۰۹/۰۹", PersianDateConverter.FormatDate(gregorian));
            Assert.Equal("۱۴۰۵/۰۹/۰۹ ۱۴:۳۰", PersianDateConverter.FormatDateTime(gregorian));
        }

        [Fact]
        public void ModernPicker_ValueIsGregorianUnspecifiedAndFormatsPersianDigits()
        {
            RunOnSta(() =>
            {
                using var picker = new ModernPicker
                {
                    ShowTime = true,
                    ShowSeconds = false,
                    UsePersianDigits = true
                };

                var expected = new DateTime(2026, 11, 30, 14, 30, 0);
                picker.Value = expected;

                Assert.Equal(expected, picker.Value);
                Assert.Equal(DateTimeKind.Unspecified, picker.Value.Kind);
                Assert.Equal("۱۴۰۵/۰۹/۰۹", picker.PersianDate);
                Assert.Equal("۱۴۰۵/۰۹/۰۹ ۱۴:۳۰", picker.PersianDateTime);
            });
        }

        [Fact]
        public void ModernPicker_TimeSelectionUpdatesValueAndRaisesValueChanged()
        {
            RunOnSta(() =>
            {
                using var picker = new ModernPicker
                {
                    ShowTime = true,
                    ShowSeconds = false,
                    Value = new DateTime(2026, 11, 30, 14, 30, 0)
                };

                int changes = 0;
                picker.ValueChanged += (_, _) => changes++;

                PersianTimePicker? timePicker = FindControl<PersianTimePicker>(picker);
                Assert.NotNull(timePicker);

                timePicker!.SetTime(9, 45);

                Assert.Equal(new DateTime(2026, 11, 30, 9, 45, 0), picker.Value);
                Assert.Equal(DateTimeKind.Unspecified, picker.Value.Kind);
                Assert.True(changes > 0);
            });
        }

        [Fact]
        public void ModernPicker_CalendarStyleJalaliDateChangePreservesTime()
        {
            RunOnSta(() =>
            {
                using var picker = new ModernPicker
                {
                    ShowTime = true,
                    ShowSeconds = false,
                    Value = new DateTime(2026, 11, 30, 14, 30, 0)
                };

                // 1405/10/01 = 2026-12-22
                picker.SetPersianDate("۱۴۰۵/۱۰/۰۱");

                Assert.Equal(new DateTime(2026, 12, 22, 14, 30, 0), picker.Value);
                Assert.Equal(DateTimeKind.Unspecified, picker.Value.Kind);
            });
        }

        [Fact]
        public void TryValidateDateRange_AcceptsEqualAndOrderedRanges()
        {
            var start = new DateTime(2026, 11, 30, 10, 0, 0);

            Assert.True(VehicleReportForm.TryValidateDateRange(start, start, out string error));
            Assert.Equal(string.Empty, error);
            Assert.True(VehicleReportForm.TryValidateDateRange(start, start.AddMinutes(1), out _));
        }

        [Fact]
        public void TryValidateDateRange_RejectsInvertedRange()
        {
            var start = new DateTime(2026, 11, 30, 10, 0, 0);

            Assert.False(VehicleReportForm.TryValidateDateRange(start.AddSeconds(1), start, out string error));
            Assert.Contains("از تاریخ", error);
            Assert.Contains("تا تاریخ", error);
        }

        [Fact]
        public async Task SearchAsync_FiltersSameJalaliDayBySelectedTimeRange()
        {
            var options = CreateOptions();
            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.AddRange(
                    NewVehicle(PersianDateConverter.ToGregorian(1405, 9, 9, 9, 0), "P1"),
                    NewVehicle(PersianDateConverter.ToGregorian(1405, 9, 9, 12, 0), "P2"),
                    NewVehicle(PersianDateConverter.ToGregorian(1405, 9, 9, 15, 0), "P3"),
                    NewVehicle(PersianDateConverter.ToGregorian(1405, 9, 10, 12, 0), "P4"));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            var from = PersianDateConverter.ToGregorian(1405, 9, 9, 10, 0);
            var to = PersianDateConverter.ToGregorian(1405, 9, 9, 14, 0);

            var (items, total) = await repository.SearchAsync(
                from, to, lineId: null, plate: "", minWeight: null, maxWeight: null, overweight: false);

            Assert.Equal(1, total);
            Assert.Equal("P2", Assert.Single(items).PlateNumber);
            Assert.Equal(new DateTime(2026, 11, 30, 12, 0, 0), items[0].Timestamp);

            // Existing inclusive boundaries are preserved for exact times.
            var (exactItems, exactTotal) = await repository.SearchAsync(
                PersianDateConverter.ToGregorian(1405, 9, 9, 12, 0),
                PersianDateConverter.ToGregorian(1405, 9, 9, 12, 0),
                lineId: null, plate: "", minWeight: null, maxWeight: null, overweight: false);

            Assert.Equal(1, exactTotal);
            Assert.Equal("P2", Assert.Single(exactItems).PlateNumber);

            var (boundaryItems, boundaryTotal) = await repository.SearchAsync(
                PersianDateConverter.ToGregorian(1405, 9, 9, 9, 0),
                PersianDateConverter.ToGregorian(1405, 9, 9, 12, 0),
                lineId: null, plate: "", minWeight: null, maxWeight: null, overweight: false);

            Assert.Equal(2, boundaryTotal);
            Assert.Equal(new[] { "P2", "P1" }, boundaryItems.Select(x => x.PlateNumber).ToArray());

            // Export path uses the same range with pageSize = int.MaxValue.
            var (exportItems, exportTotal) = await repository.SearchAsync(
                from, to, lineId: null, plate: "", minWeight: null, maxWeight: null, overweight: false,
                page: 1, pageSize: int.MaxValue);
            Assert.Equal(1, exportTotal);
            Assert.Equal("P2", Assert.Single(exportItems).PlateNumber);
        }

        [Fact]
        public void VehicleReportForm_OpensWithModernPersianDateTimePickers()
        {
            RunOnSta(() =>
            {
                var options = CreateOptions();
                using (var context = new AppDbContext(options))
                {
                    context.Database.EnsureCreated();
                    context.Vehicles.Add(NewVehicle(
                        PersianDateConverter.ToGregorian(1405, 9, 9, 12, 0), "TEST-12"));
                    context.SaveChanges();
                }

                var repository = new SqlRepository(new TestDbContextFactory(options));
                using var form = new VehicleReportForm(repository, new StubPlateRecognitionService());

                form.Show();
                Application.DoEvents();

                var from = Assert.IsType<ModernPicker>(form.Controls.Find("dtFrom", true).Single());
                var to = Assert.IsType<ModernPicker>(form.Controls.Find("dtTo", true).Single());
                var group = Assert.IsType<GroupBox>(form.Controls.Find("grpFilters", true).Single());
                var grid = Assert.IsType<DataGridView>(form.Controls.Find("dgvVehicles", true).Single());
                var search = Assert.IsType<Button>(form.Controls.Find("btnSearch", true).Single());

                Assert.True(from.Visible);
                Assert.True(to.Visible);
                Assert.True(from.IsHandleCreated);
                Assert.True(to.IsHandleCreated);
                Assert.True(from.Left >= 0 && from.Right <= group.ClientSize.Width,
                    $"from bounds={from.Bounds}, group={group.ClientSize}");
                Assert.True(to.Left >= 0 && to.Right <= group.ClientSize.Width,
                    $"to bounds={to.Bounds}, group={group.ClientSize}");
                Assert.True(to.Right < from.Left, $"RTL order expected: to={to.Bounds}, from={from.Bounds}");

                TextBox? fromDisplay = FindControl<TextBox>(from);
                TextBox? toDisplay = FindControl<TextBox>(to);
                Assert.NotNull(fromDisplay);
                Assert.NotNull(toDisplay);
                int fromRequired = TextRenderer.MeasureText(from.PersianDate, fromDisplay!.Font).Width;
                int toRequired = TextRenderer.MeasureText(to.PersianDate, toDisplay!.Font).Width;
                Assert.True(fromDisplay.Width >= fromRequired,
                    $"from date clipped: display={fromDisplay.Width}, required={fromRequired}, text={from.PersianDate}");
                Assert.True(toDisplay.Width >= toRequired,
                    $"to date clipped: display={toDisplay.Width}, required={toRequired}, text={to.PersianDate}");

                NumericUpDown[] visibleTimeEditors = FindControls<NumericUpDown>(from)
                    .Where(n => n.Visible)
                    .ToArray();
                Assert.Equal(2, visibleTimeEditors.Length);
                Assert.All(visibleTimeEditors, n => Assert.True(n.Width > 0));

                Assert.Equal(RightToLeft.Yes, from.RightToLeft);
                Assert.Equal(RightToLeft.Yes, to.RightToLeft);
                Assert.True(from.ShowTime);
                Assert.True(to.ShowTime);
                Assert.False(from.ShowSeconds);
                Assert.False(to.ShowSeconds);
                Assert.True(from.UsePersianDigits);
                Assert.True(to.UsePersianDigits);
                Assert.Equal(DateTimeKind.Unspecified, from.Value.Kind);
                Assert.Equal(DateTimeKind.Unspecified, to.Value.Kind);
                Assert.True(from.Value <= to.Value);
                Assert.Matches("^[۰-۹]{4}/[۰-۹]{2}/[۰-۹]{2}$", from.PersianDate);

                from.Value = PersianDateConverter.ToGregorian(1405, 9, 9, 10, 0);
                to.Value = PersianDateConverter.ToGregorian(1405, 9, 9, 14, 0);
                search.PerformClick();
                PumpUntil(() => grid.Rows.Count == 1, TimeSpan.FromSeconds(5));
                Assert.Equal(1, grid.Rows.Count);
                Assert.Equal("TEST-12", grid.Rows[0].Cells["PlateNumber"].Value);

                from.Value = PersianDateConverter.ToGregorian(1405, 9, 9, 13, 0);
                search.PerformClick();
                PumpUntil(() => grid.Rows.Count == 0, TimeSpan.FromSeconds(5));
                Assert.Equal(0, grid.Rows.Count);

                var exportTable = form.ToDataTable(new List<VehicleReportDto>
                {
                    new()
                    {
                        Id = 1,
                        Timestamp = PersianDateConverter.ToGregorian(1405, 9, 9, 12, 0),
                        PlateNumber = "TEST-12",
                        LineName = "Line1",
                        Speed = 60,
                        TotalWeight = 10000,
                        AxleCount = 2
                    }
                });
                Assert.Equal(23, exportTable.Columns.Count);
                Assert.Equal("ردیف", exportTable.Columns[0].ColumnName);
                Assert.Equal("شماره پلاک", exportTable.Columns[2].ColumnName);
                Assert.Equal("تاریخ و زمان", exportTable.Columns[22].ColumnName);
                Assert.Equal("TEST-12", exportTable.Rows[0]["شماره پلاک"]);

                form.Close();
            });
        }

        private static VehicleEntity NewVehicle(DateTime timestamp, string plate) => new()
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
                .UseInMemoryDatabase($"DateTimePicker_{Guid.NewGuid():N}")
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
        }

        private static T? FindControl<T>(Control root) where T : Control
        {
            foreach (Control child in root.Controls)
            {
                if (child is T match)
                    return match;

                T? nested = FindControl<T>(child);
                if (nested != null)
                    return nested;
            }

            return null;
        }

        private static IEnumerable<T> FindControls<T>(Control root) where T : Control
        {
            foreach (Control child in root.Controls)
            {
                if (child is T match)
                    yield return match;

                foreach (T nested in FindControls<T>(child))
                    yield return nested;
            }
        }

        private static void PumpUntil(Func<bool> condition, TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (!condition() && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Application.DoEvents();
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
}
