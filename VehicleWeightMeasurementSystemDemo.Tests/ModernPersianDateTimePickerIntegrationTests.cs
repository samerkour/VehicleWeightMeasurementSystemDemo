using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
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
        public void ModernPicker_DateSectionsDisplayOneAndTwoDigitDaysWithoutClipping()
        {
            RunOnSta(() =>
            {
                using var picker = new ModernPicker
                {
                    ShowTime = true,
                    ShowSeconds = false,
                    UsePersianDigits = true,
                    Value = PersianDateConverter.ToGregorian(1405, 5, 1, 9, 0)
                };

                var boxes = FindDateBoxes(picker);
                Assert.Equal("۱۴۰۵", boxes.Year.Text);
                Assert.Equal("۰۵", boxes.Month.Text);
                Assert.Equal("۰۱", boxes.Day.Text);

                foreach (Size size in new[] { new Size(500, 60), new Size(400, 50), new Size(320, 40) })
                {
                    picker.Size = size;
                    picker.PerformLayout();
                    Application.DoEvents();

                    Assert.True(boxes.Year.Width >= TextRenderer.MeasureText(boxes.Year.Text, boxes.Year.Font).Width,
                        $"Year clipped at {size}: {boxes.Year.Bounds}, text={boxes.Year.Text}");
                    Assert.True(boxes.Month.Width >= TextRenderer.MeasureText(boxes.Month.Text, boxes.Month.Font).Width,
                        $"Month clipped at {size}: {boxes.Month.Bounds}, text={boxes.Month.Text}");
                    Assert.True(boxes.Day.Width >= TextRenderer.MeasureText(boxes.Day.Text, boxes.Day.Font).Width,
                        $"Day clipped at {size}: {boxes.Day.Bounds}, text={boxes.Day.Text}");
                    Assert.True(boxes.Day.Width >= TextRenderer.MeasureText("۳۱", boxes.Day.Font).Width,
                        $"Day box too narrow for two digits at {size}: {boxes.Day.Bounds}");
                    Assert.True(boxes.Year.Left < boxes.Month.Left && boxes.Month.Left < boxes.Day.Left,
                        $"Unexpected section order at {size}: year={boxes.Year.Bounds}, month={boxes.Month.Bounds}, day={boxes.Day.Bounds}");
                    Assert.True(boxes.Year.Right <= boxes.Month.Left && boxes.Month.Right <= boxes.Day.Left,
                        $"Sections overlap at {size}: year={boxes.Year.Bounds}, month={boxes.Month.Bounds}, day={boxes.Day.Bounds}");

                    Control panel = boxes.Day.Parent!;
                    foreach (TextBox box in new[] { boxes.Year, boxes.Month, boxes.Day })
                    {
                        Assert.True(box.Left >= 0 && box.Top >= 0 &&
                                    box.Right <= panel.ClientSize.Width &&
                                    box.Bottom <= panel.ClientSize.Height,
                            $"{box.Name} clipped at {size}: {box.Bounds}, panel={panel.ClientSize}");
                    }
                }

                picker.Value = PersianDateConverter.ToGregorian(1405, 5, 31, 9, 0);
                Assert.Equal("۳۱", boxes.Day.Text);
                Assert.True(boxes.Day.Width >= TextRenderer.MeasureText("۳۱", boxes.Day.Font).Width);

                picker.UsePersianDigits = false;
                Assert.Equal("1405", boxes.Year.Text);
                Assert.Equal("05", boxes.Month.Text);
                Assert.Equal("31", boxes.Day.Text);
            });
        }

        [Fact]
        public void PersianCalendarPopup_DayButtonsFitTwoDigitPersianDays()
        {
            RunOnSta(() =>
            {
                using var popup = new PersianCalendarPopup
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-2000, -2000),
                    SelectedDate = PersianDateConverter.ToGregorian(1405, 9, 9)
                };

                popup.Show();
                Application.DoEvents();
                popup.PerformLayout();
                Application.DoEvents();

                Button[] dayButtons = FindControls<Button>(popup)
                    .Where(b => b.Tag is DateTime)
                    .ToArray();

                Assert.Equal(30, dayButtons.Length);
                Assert.Contains(dayButtons, b => b.Text == "۳۰");
                foreach (Button button in dayButtons)
                {
                    Size required = TextRenderer.MeasureText(button.Text, button.Font);
                    Assert.True(button.Width >= required.Width + 4,
                        $"Day {button.Text} width clipped: button={button.Size}, required={required}");
                    Assert.True(button.Height >= required.Height + 4,
                        $"Day {button.Text} height clipped: button={button.Size}, required={required}");
                }

                popup.Close();
            });
        }

        [Fact]
        public void PersianTimePicker_DisplaysHourAndMinuteLabelsWithoutOverlap()
        {
            RunOnSta(() =>
            {
                using var host = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-2000, -2000),
                    Size = new Size(420, 160)
                };
                using var picker = new ModernPicker
                {
                    Location = new Point(20, 20),
                    Size = new Size(320, 40),
                    ShowTime = true,
                    ShowSeconds = false,
                    UsePersianDigits = true,
                    Value = PersianDateConverter.ToGregorian(1405, 9, 9, 14, 30, 0)
                };
                host.Controls.Add(picker);
                host.Show();
                Application.DoEvents();

                PersianTimePicker? timePicker = FindControl<PersianTimePicker>(picker);
                Assert.NotNull(timePicker);
                Label hourUnit = FindControls<Label>(timePicker!)
                    .Single(l => l.Name == "lblHourUnit");
                Label minuteUnit = FindControls<Label>(timePicker!)
                    .Single(l => l.Name == "lblMinuteUnit");
                Assert.Equal("H", hourUnit.Text);
                Assert.Equal("M", minuteUnit.Text);
                Assert.True(hourUnit.Visible);
                Assert.True(minuteUnit.Visible);

                NumericUpDown[] editors = FindControls<NumericUpDown>(timePicker!)
                    .Where(n => n.Visible)
                    .ToArray();
                Assert.Equal(2, editors.Length);
                Control panel = hourUnit.Parent!;
                Assert.Equal(panel, editors[0].Parent);
                Assert.Equal(panel, minuteUnit.Parent);

                Assert.True(editors[0].Left < hourUnit.Left &&
                            hourUnit.Left < editors[1].Left &&
                            editors[1].Left < minuteUnit.Left,
                    $"Unexpected time layout: hour={editors[0].Bounds}, H={hourUnit.Bounds}, " +
                    $"minute={editors[1].Bounds}, M={minuteUnit.Bounds}");
                Assert.True(editors[0].Right <= hourUnit.Left &&
                            hourUnit.Right <= editors[1].Left &&
                            editors[1].Right <= minuteUnit.Left,
                    $"Time fields overlap: hour={editors[0].Bounds}, H={hourUnit.Bounds}, " +
                    $"minute={editors[1].Bounds}, M={minuteUnit.Bounds}");
                foreach (Control control in new Control[] { editors[0], hourUnit, editors[1], minuteUnit })
                {
                    Assert.True(control.Left >= 0 && control.Top >= 0 &&
                                control.Right <= panel.ClientSize.Width &&
                                control.Bottom <= panel.ClientSize.Height,
                        $"{control.Name} clipped: bounds={control.Bounds}, panel={panel.ClientSize}");
                }

                Assert.True(editors[0].Width >= TextRenderer.MeasureText("23", editors[0].Font).Width + 2);
                Assert.True(editors[1].Width >= TextRenderer.MeasureText("59", editors[1].Font).Width + 2);

                host.Close();
            });
        }

        [Fact]
        public void ModernPicker_ManualEditingSupportsPersianAndEnglishDigitsAndRejectsInvalidDates()
        {
            RunOnSta(() =>
            {
                using var host = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-2000, -2000),
                    Size = new Size(520, 180)
                };
                using var picker = new ModernPicker
                {
                    Location = new Point(20, 20),
                    Size = new Size(400, 50),
                    ShowTime = true,
                    ShowSeconds = false,
                    UsePersianDigits = true,
                    Value = PersianDateConverter.ToGregorian(1405, 9, 9, 14, 30, 0)
                };
                var other = new TextBox { Location = new Point(20, 100) };
                host.Controls.Add(picker);
                host.Controls.Add(other);
                host.Show();
                Application.DoEvents();

                var boxes = FindDateBoxes(picker);
                int changes = 0;
                picker.ValueChanged += (_, _) => changes++;

                // English digits are accepted and normalized to the configured digit style.
                boxes.Year.Text = "1405";
                boxes.Month.Text = "05";
                boxes.Day.Text = "31";
                Application.DoEvents();
                PressKey(boxes.Day, Keys.Enter);

                DateTime expected = PersianDateConverter.ToGregorian(1405, 5, 31, 14, 30, 0);
                Assert.Equal(expected, picker.Value);
                Assert.Equal(DateTimeKind.Unspecified, picker.Value.Kind);
                Assert.Equal("۱۴۰۵", boxes.Year.Text);
                Assert.Equal("۰۵", boxes.Month.Text);
                Assert.Equal("۳۱", boxes.Day.Text);
                Assert.True(changes > 0);

                // Persian digits work as well.
                boxes.Month.Text = "۰۹";
                boxes.Day.Text = "۰۹";
                Application.DoEvents();
                PressKey(boxes.Day, Keys.Enter);
                expected = PersianDateConverter.ToGregorian(1405, 9, 9, 14, 30, 0);
                Assert.Equal(expected, picker.Value);
                Assert.Equal("۰۹", boxes.Month.Text);
                Assert.Equal("۰۹", boxes.Day.Text);

                // Invalid day for the selected Jalali month is rejected and restored on commit.
                boxes.Day.Text = "۳۱";
                Application.DoEvents();
                Assert.Equal(expected, picker.Value);
                PressKey(boxes.Day, Keys.Enter);
                Assert.Equal(expected, picker.Value);
                Assert.Equal("۰۹", boxes.Day.Text);

                // Invalid month is rejected.
                boxes.Month.Text = "۱۳";
                Application.DoEvents();
                Assert.Equal(expected, picker.Value);
                PressKey(boxes.Month, Keys.Enter);
                Assert.Equal(expected, picker.Value);
                Assert.Equal("۰۹", boxes.Month.Text);

                // Day zero is rejected.
                boxes.Day.Text = "۰۰";
                Application.DoEvents();
                Assert.Equal(expected, picker.Value);
                PressKey(boxes.Day, Keys.Enter);
                Assert.Equal(expected, picker.Value);
                Assert.Equal("۰۹", boxes.Day.Text);

                // Editing multiple sections before committing works: month 09/day 31 is
                // invalid, but changing the month to 05 makes the combined date valid.
                boxes.Day.Text = "۳۱";
                boxes.Month.Text = "۰۵";
                Application.DoEvents();
                expected = PersianDateConverter.ToGregorian(1405, 5, 31, 14, 30, 0);
                Assert.Equal(expected, picker.Value);
                PressKey(boxes.Month, Keys.Enter);
                Assert.Equal("۰۵", boxes.Month.Text);
                Assert.Equal("۳۱", boxes.Day.Text);

                // Dates outside MinDate/MaxDate are rejected.
                picker.MinDate = PersianDateConverter.ToGregorian(1405, 1, 1);
                picker.MaxDate = PersianDateConverter.ToGregorian(1405, 12, 29);
                boxes.Year.Text = "1404";
                Application.DoEvents();
                Assert.Equal(expected, picker.Value);
                PressKey(boxes.Year, Keys.Enter);
                Assert.Equal(expected, picker.Value);
                Assert.Equal("۱۴۰۵", boxes.Year.Text);

                // Leaving the date area restores invalid in-progress text.
                boxes.Month.Text = "۱۳";
                boxes.Month.Focus();
                Application.DoEvents();
                other.Focus();
                Application.DoEvents();
                Application.DoEvents();
                Assert.Equal(expected, picker.Value);
                Assert.Equal("۰۵", boxes.Month.Text);

                host.Close();
            });
        }

        [Fact]
        public void ModernPicker_ManualEditingSupportsArrowKeysFocusNavigationAndEscape()
        {
            RunOnSta(() =>
            {
                using var host = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-2000, -2000),
                    Size = new Size(520, 180)
                };
                using var picker = new ModernPicker
                {
                    Location = new Point(20, 20),
                    Size = new Size(400, 50),
                    ShowTime = true,
                    ShowSeconds = false,
                    UsePersianDigits = true,
                    Value = PersianDateConverter.ToGregorian(1405, 9, 9, 10, 0, 0)
                };
                host.Controls.Add(picker);
                host.Show();
                Application.DoEvents();

                var boxes = FindDateBoxes(picker);
                Assert.Equal(0, boxes.Year.TabIndex);
                Assert.Equal(1, boxes.Month.TabIndex);
                Assert.Equal(2, boxes.Day.TabIndex);
                Assert.True(boxes.Year.TabStop && boxes.Month.TabStop && boxes.Day.TabStop);

                boxes.Day.Focus();
                Application.DoEvents();
                PressKey(boxes.Day, Keys.Up);
                Assert.Equal(PersianDateConverter.ToGregorian(1405, 9, 10, 10, 0, 0), picker.Value);
                Assert.Equal("۱۰", boxes.Day.Text);

                PressKey(boxes.Day, Keys.Down);
                Assert.Equal(PersianDateConverter.ToGregorian(1405, 9, 9, 10, 0, 0), picker.Value);
                Assert.Equal("۰۹", boxes.Day.Text);

                boxes.Month.Focus();
                Application.DoEvents();
                PressKey(boxes.Month, Keys.Up);
                Assert.Equal(PersianDateConverter.ToGregorian(1405, 10, 9, 10, 0, 0), picker.Value);
                Assert.Equal("۱۰", boxes.Month.Text);

                boxes.Year.Focus();
                Application.DoEvents();
                PressKey(boxes.Year, Keys.Down);
                Assert.Equal(PersianDateConverter.ToGregorian(1404, 10, 9, 10, 0, 0), picker.Value);
                Assert.Equal("۱۴۰۴", boxes.Year.Text);

                boxes.Year.Focus();
                Application.DoEvents();
                PressKey(boxes.Year, Keys.Right);
                Assert.True(boxes.Month.Focused);
                PressKey(boxes.Month, Keys.Right);
                Assert.True(boxes.Day.Focused);
                PressKey(boxes.Day, Keys.Left);
                Assert.True(boxes.Month.Focused);

                DateTime beforeEscape = picker.Value;
                boxes.Day.Focus();
                Application.DoEvents();
                boxes.Day.Text = "۲۰";
                Application.DoEvents();
                Assert.Equal(PersianDateConverter.ToGregorian(1404, 10, 20, 10, 0, 0), picker.Value);
                PressKey(boxes.Day, Keys.Escape);
                Assert.Equal(beforeEscape, picker.Value);
                Assert.Equal("۰۹", boxes.Day.Text);

                host.Close();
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
        public async Task SearchAsync_CombinesSwappedPlateDisplayOrderWithWholeEndingDay()
        {
            var options = CreateOptions();
            var day = new DateTime(2026, 11, 30, 0, 0, 0);
            const string rawPlate = "\u200F۶۸ ایران ۱۱۴ ع ۹۸";

            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);
                context.Vehicles.AddRange(
                    NewVehicle(day.AddHours(9), rawPlate),
                    NewVehicle(day.AddHours(15).AddMinutes(30), rawPlate),
                    NewVehicle(day.AddHours(16), "\u200F۱۲ ایران ۳۴۵ ب ۶۷"),
                    NewVehicle(day.AddDays(1), rawPlate));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            foreach (string query in new[] { "۹۸ ایران ۱۱۴ ع ۶۸", "98 ایران 114 ع 68", "٩٨ ايران ١١٤ ع ٦٨" })
            {
                var (items, total) = await repository.SearchAsync(
                    day, day.AddHours(10), lineId: null, plate: query,
                    minWeight: null, maxWeight: null, overweight: false,
                    includeToDateWholeDay: true);

                Assert.Equal(2, total);
                Assert.All(items, x => Assert.Equal(rawPlate, x.PlateNumber));
            }

            // Without whole-ending-day mode, an explicit non-zero upper time
            // keeps its exact inclusive meaning.
            var (exactItems, exactTotal) = await repository.SearchAsync(
                day, day.AddHours(10), lineId: null, plate: "۹۸ ایران ۱۱۴ ع ۶۸",
                minWeight: null, maxWeight: null, overweight: false);

            Assert.Equal(1, exactTotal);
            Assert.Equal(day.AddHours(9), Assert.Single(exactItems).Timestamp);
        }

        [Fact]
        public async Task SearchAsync_DateOnlyUpperBoundIncludesEntireEndingDay()
        {
            var options = CreateOptions();
            var day = PersianDateConverter.ToGregorian(1405, 9, 9);
            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);
                context.Vehicles.AddRange(
                    NewVehicle(day, "P0"),
                    NewVehicle(day.AddHours(9), "P1"),
                    NewVehicle(day.AddHours(15).AddMinutes(30), "P2"),
                    NewVehicle(day.AddDays(1), "P3"));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            // A date-only upper bound (midnight) covers all non-zero times of
            // that Jalali/Gregorian day but not the next day.
            var (items, total) = await repository.SearchAsync(
                day, day, lineId: null, plate: "", minWeight: null, maxWeight: null, overweight: false);

            Assert.Equal(3, total);
            Assert.Equal(new[] { "P2", "P1", "P0" }, items.Select(x => x.PlateNumber).ToArray());
            Assert.Equal(day, items[0].Timestamp.Date);

            // Explicit calendar-day mode with a non-zero upper time also includes
            // the remainder of the ending day.
            var (wholeDayItems, wholeDayTotal) = await repository.SearchAsync(
                day, day.AddHours(10), lineId: null, plate: "",
                minWeight: null, maxWeight: null, overweight: false,
                includeToDateWholeDay: true);

            Assert.Equal(3, wholeDayTotal);
            Assert.Equal(new[] { "P2", "P1", "P0" }, wholeDayItems.Select(x => x.PlateNumber).ToArray());
        }

        [Fact]
        public async Task SearchAsync_RejectsInvertedDateRange()
        {
            var options = CreateOptions();
            var day = PersianDateConverter.ToGregorian(1405, 9, 9);
            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);
                context.Vehicles.Add(NewVehicle(day.AddHours(12), "P1"));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            await Assert.ThrowsAsync<ArgumentException>(() => repository.SearchAsync(
                day.AddHours(13), day.AddHours(12), lineId: null, plate: "",
                minWeight: null, maxWeight: null, overweight: false));
        }

        [Fact]
        public void VehicleReportForm_SearchIncludesEntireEndingDayAndCorrectedPlateOrder()
        {
            RunOnSta(() =>
            {
                var options = CreateOptions();
                var day = PersianDateConverter.ToGregorian(1405, 9, 9);
                const string rawPlate = "\u200F۶۸ ایران ۱۱۴ ع ۹۸";

                using (var context = new AppDbContext(options))
                {
                    context.Database.EnsureCreated();
                    context.Vehicles.RemoveRange(context.Vehicles);
                    context.Vehicles.AddRange(
                        NewVehicle(day.AddHours(15).AddMinutes(30), rawPlate),
                        NewVehicle(day.AddDays(1), rawPlate));
                    context.SaveChanges();
                }

                var repository = new SqlRepository(new TestDbContextFactory(options));
                using var form = new VehicleReportForm(repository, new StubPlateRecognitionService());
                form.Show();
                Application.DoEvents();

                var from = Assert.IsType<ModernPicker>(form.Controls.Find("dtFrom", true).Single());
                var to = Assert.IsType<ModernPicker>(form.Controls.Find("dtTo", true).Single());
                var grid = Assert.IsType<DataGridView>(form.Controls.Find("dgvVehicles", true).Single());
                var search = Assert.IsType<Button>(form.Controls.Find("btnSearch", true).Single());

                from.Value = PersianDateConverter.ToGregorian(1405, 9, 9, 9, 0);
                to.Value = PersianDateConverter.ToGregorian(1405, 9, 9, 10, 0);

                search.PerformClick();
                PumpUntil(() => grid.Rows.Count == 1, TimeSpan.FromSeconds(5));

                Assert.Equal(1, grid.Rows.Count);
                Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸", grid.Rows[0].Cells["PlateNumber"].Value);

                form.Close();
            });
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

                foreach (ModernPicker picker in new[] { from, to })
                {
                    var boxes = FindDateBoxes(picker);
                    string[] expectedParts = picker.PersianDate.Split('/');
                    Assert.Equal(3, expectedParts.Length);
                    Assert.Equal(expectedParts[0], boxes.Year.Text);
                    Assert.Equal(expectedParts[1], boxes.Month.Text);
                    Assert.Equal(expectedParts[2], boxes.Day.Text);

                    int yearRequired = TextRenderer.MeasureText(boxes.Year.Text, boxes.Year.Font).Width;
                    int monthRequired = TextRenderer.MeasureText(boxes.Month.Text, boxes.Month.Font).Width;
                    int dayRequired = TextRenderer.MeasureText(boxes.Day.Text, boxes.Day.Font).Width;
                    int twoDigitDayRequired = TextRenderer.MeasureText("۳۱", boxes.Day.Font).Width;
                    Assert.True(boxes.Year.Width >= yearRequired,
                        $"{picker.Name} year clipped: width={boxes.Year.Width}, required={yearRequired}, text={boxes.Year.Text}");
                    Assert.True(boxes.Month.Width >= monthRequired,
                        $"{picker.Name} month clipped: width={boxes.Month.Width}, required={monthRequired}, text={boxes.Month.Text}");
                    Assert.True(boxes.Day.Width >= dayRequired,
                        $"{picker.Name} day clipped: width={boxes.Day.Width}, required={dayRequired}, text={boxes.Day.Text}");
                    Assert.True(boxes.Day.Width >= twoDigitDayRequired,
                        $"{picker.Name} day box too narrow for two digits: width={boxes.Day.Width}, required={twoDigitDayRequired}");
                    Assert.True(boxes.Year.Left < boxes.Month.Left && boxes.Month.Left < boxes.Day.Left,
                        $"{picker.Name} date sections should render year, month, day left-to-right. " +
                        $"year={boxes.Year.Bounds}, month={boxes.Month.Bounds}, day={boxes.Day.Bounds}");
                    Assert.True(boxes.Year.Right <= boxes.Month.Left && boxes.Month.Right <= boxes.Day.Left,
                        $"{picker.Name} date sections overlap: year={boxes.Year.Bounds}, month={boxes.Month.Bounds}, day={boxes.Day.Bounds}");
                }

                var fromBoxes = FindDateBoxes(from);
                var toBoxes = FindDateBoxes(to);
                Assert.Equal(fromBoxes.Day.Width, toBoxes.Day.Width);
                Assert.Equal(fromBoxes.Month.Width, toBoxes.Month.Width);
                Assert.Equal(fromBoxes.Year.Width, toBoxes.Year.Width);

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

        private static (TextBox Year, TextBox Month, TextBox Day) FindDateBoxes(Control root)
        {
            TextBox Find(string name)
            {
                TextBox? box = root.Controls.Find(name, true).OfType<TextBox>().SingleOrDefault();
                Assert.NotNull(box);
                return box!;
            }

            return (Find("txtDateYear"), Find("txtDateMonth"), Find("txtDateDay"));
        }

        private static void PressKey(Control control, Keys key)
        {
            MethodInfo? onKeyDown = typeof(Control).GetMethod(
                "OnKeyDown",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(onKeyDown);
            onKeyDown!.Invoke(control, new object[] { new KeyEventArgs(key) });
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
