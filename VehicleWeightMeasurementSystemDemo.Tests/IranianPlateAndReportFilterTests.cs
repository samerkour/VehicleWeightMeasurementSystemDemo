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
using VehicleWeightMeasurementSystemDemo;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Abstractions;
using VehicleWeightMeasurementSystemDemo.Controls;
using VehicleWeightMeasurementSystemDemo.Domain.Entities;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using VehicleWeightMeasurementSystemDemo.Infrastructure.Persistence;
using VehicleWeightMeasurementSystemDemo.Reports;
using Xunit;

namespace VehicleWeightMeasurementSystemDemo.Tests
{
    public class IranianPlateAndReportFilterTests
    {
        [Fact]
        public void NormalizeForComparison_HandlesDigitsVariantsSeparatorsAndInvisibleCharacters()
        {
            const string expected = "68ایران114ع98";

            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("۶۸ ایران ۱۱۴ ع ۹۸"));
            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("68 ایران 114 ع 98"));
            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("٦٨ ايران ١١٤ ع ٩٨"));
            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("\u200F68/ایران-114|ع_98"));
            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("۶۸\u200Cایران\u200D۱۱۴\u200Eع\u200B۹۸"));
            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("۶۸ - ایران / ۱۱۴ | ع . ۹۸"));
            Assert.Equal(expected, IranianPlateHelper.NormalizeForComparison("68 IRAN 114 ع 98"));

            // Meaningful letters/sections are preserved; only separators/spaces are ignored.
            Assert.Equal("12ایران345الف67",
                IranianPlateHelper.NormalizeForComparison("۱۲ ایران ۳۴۵ الف ۶۷"));

            // Backwards-compatible helper delegates to the same comparison normalization.
            Assert.Equal(expected, PersianCalendarHelper.NormalizePlate("۶۸ ایران ۱۱۴ ع ۹۸"));
        }

        [Fact]
        public void FormatDisplay_FormatsStandardIranianPlateAndPartialInputs()
        {
            const string display = "۶۸ | ایران | ۱۱۴ | ع | ۹۸";

            Assert.Equal(display, IranianPlateHelper.FormatDisplay("۶۸ ایران ۱۱۴ ع ۹۸"));
            Assert.Equal(display, IranianPlateHelper.FormatDisplay("68 ایران 114 ع 98"));
            Assert.Equal(display, IranianPlateHelper.FormatDisplay("٦٨ ايران ١١٤ ع ٩٨"));
            Assert.Equal(display, IranianPlateHelper.FormatDisplay("68|ایران|114|ع|98"));
            Assert.Equal(display, IranianPlateHelper.FormatDisplay("۶۸ایران۱۱۴ع۹۸"));

            Assert.Equal("۱۱۴ | ع", IranianPlateHelper.FormatDisplay("۱۱۴ ع"));
            Assert.Equal("ع | ۹۸", IranianPlateHelper.FormatDisplay("ع ۹۸"));
            Assert.Equal(string.Empty, IranianPlateHelper.FormatDisplay("   "));
        }

        [Fact]
        public void Matches_SupportsFullPartialSectionSpacedAndDigitVariantSearch()
        {
            const string stored = "\u200F۶۸ ایران ۱۱۴ ع ۹۸";
            const string storedWithArabicAndSeparators = "\u200F٦٨-ايران-١١٤-ع-٩٨";

            string[] matchingQueries =
            {
                "۶۸ ایران ۱۱۴ ع ۹۸",
                "68 ایران 114 ع 98",
                "68|ایران|114|ع|98",
                "68/ایران/114/ع/98",
                "68-ایران-114-ع-98",
                "۶۸ایران۱۱۴ع۹۸",
                "۱۱۴ ع",
                "114 ع",
                "ع ۹۸",
                "ع 98",
                "۶۸ ایران",
                "68 ایران",
                "۱۱۴",
                "٩٨"
            };

            foreach (string query in matchingQueries)
            {
                Assert.True(IranianPlateHelper.Matches(stored, query), $"Expected '{query}' to match '{stored}'.");
                Assert.True(IranianPlateHelper.Matches(storedWithArabicAndSeparators, query),
                    $"Expected '{query}' to match stored Arabic/separator plate.");
            }

            Assert.False(IranianPlateHelper.Matches(stored, "۱۱۵"));
            Assert.False(IranianPlateHelper.Matches(stored, "۱۱۵ ع"));
            Assert.False(IranianPlateHelper.Matches(stored, "۹۸ ب"));
            Assert.True(IranianPlateHelper.Matches(stored, "۹۸ ع"));
            Assert.True(IranianPlateHelper.Matches(stored, "   "));
        }

        [Fact]
        public void NormalizePlateForDisplay_FormatsStandardPlateWithSpacesAndPersianDigits()
        {
            const string expected = "۶۸ ایران ۱۱۴ ع ۹۸";

            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay("۶۸ ایران ۱۱۴ ع ۹۸"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay("68 ایران 114 ع 98"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay("٦٨ ايران ١١٤ ع ٩٨"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay("68|ایران|114|ع|98"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay(" 68 / IRAN / 114 / ع / 98 "));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay("۶۸ایران۱۱۴ع۹۸"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForDisplay("\u200F۶۸ ایران ۱۱۴ ع ۹۸"));

            // Second required example and incomplete/unrecognized values.
            Assert.Equal("۵۸ ایران ۳۶۲ ص ۴۴",
                IranianPlateHelper.NormalizePlateForDisplay("58 ایران 362 ص 44"));
            Assert.Equal("۵۸ ایران ۳۶۲ ص ۴۴",
                IranianPlateHelper.NormalizePlateForDisplay("\u200F٥٨ ایران ٣٦٢ ص ٤٤"));
            Assert.Equal("ع ۹۸", IranianPlateHelper.NormalizePlateForDisplay("ع ۹۸"));
            Assert.Equal("۱۱۴ ع", IranianPlateHelper.NormalizePlateForDisplay("۱۱۴ ع"));
            Assert.Equal("TEST-12", IranianPlateHelper.NormalizePlateForDisplay("TEST-12"));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForDisplay(null));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForDisplay("   "));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForDisplay("|||"));

            // Display normalization keeps meaningful spaces and is independent
            // from the compact search representation.
            Assert.NotEqual(expected, IranianPlateHelper.NormalizePlateForSearch("۶۸ ایران ۱۱۴ ع ۹۸"));
        }

        [Fact]
        public void NormalizeStoredPlateForDisplay_SwapsOnlyLeadingAndTrailingSections()
        {
            Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸",
                IranianPlateHelper.NormalizeStoredPlateForDisplay("۶۸ ایران ۱۱۴ ع ۹۸"));
            Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸",
                IranianPlateHelper.NormalizeStoredPlateForDisplay("\u200F٦٨-ايران-١١٤-ع-٩٨"));
            Assert.Equal("۱۸ ایران ۲۴۴ س ۱۱",
                IranianPlateHelper.NormalizeStoredPlateForDisplay("۱۱ ایران ۲۴۴ س ۱۸"));
            Assert.Equal("۴۴ ایران ۳۶۲ ص ۵۸",
                IranianPlateHelper.NormalizeStoredPlateForDisplay("58 ایران 362 ص 44"));

            // Partial/unrecognized values keep their existing display behavior.
            Assert.Equal("ع ۹۸", IranianPlateHelper.NormalizeStoredPlateForDisplay("ع ۹۸"));
            Assert.Equal("۱۱۴ ع", IranianPlateHelper.NormalizeStoredPlateForDisplay("۱۱۴ ع"));
            Assert.Equal("TEST-12", IranianPlateHelper.NormalizeStoredPlateForDisplay("TEST-12"));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizeStoredPlateForDisplay(null));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizeStoredPlateForDisplay("   "));

            // Generic display normalization used by the input control is not swapped.
            Assert.Equal("۶۸ ایران ۱۱۴ ع ۹۸",
                IranianPlateHelper.NormalizePlateForDisplay("۶۸ ایران ۱۱۴ ع ۹۸"));

            var dto = new VehicleReportDto { PlateNumber = "۶۸ ایران ۱۱۴ ع ۹۸" };
            Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸", dto.PlateNumberDisplay);
            Assert.Equal("۶۸ ایران ۱۱۴ ع ۹۸", dto.PlateNumber);
            Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸", dto.PlateNumberDisplay);
        }

        [Fact]
        public void LeftToRightPlatePaintText_ForcesComponentOrderInRtlGrid()
        {
            const string display = "۵۸ ایران ۳۶۲ ص ۴۴";
            string paintText = VehicleReportForm.BuildLeftToRightPlatePaintText(display);

            Assert.Equal(
                "\u202A۵۸\u200E ایران\u200E ۳۶۲\u200E ص\u200E ۴۴\u202C",
                paintText);
            // The plain display string stays free of invisible controls for
            // cell Value/FormattedValue, sorting and Excel export.
            Assert.Equal(display, IranianPlateHelper.NormalizePlateForDisplay("58 ایران 362 ص 44"));
            Assert.Equal(string.Empty, VehicleReportForm.BuildLeftToRightPlatePaintText(""));
            Assert.Equal("\u202ATEST-12\u202C", VehicleReportForm.BuildLeftToRightPlatePaintText("TEST-12"));
        }

        [Fact]
        public void NormalizePlateForSearch_ProducesIndependentComparisonFriendlyForm()
        {
            Assert.Equal("ع98", IranianPlateHelper.NormalizePlateForSearch("ع ۹۸"));
            Assert.Equal("114ع", IranianPlateHelper.NormalizePlateForSearch("۱۱۴ ع"));
            Assert.Equal("68ایران", IranianPlateHelper.NormalizePlateForSearch("۶۸ ایران"));
            Assert.Equal("114ع98", IranianPlateHelper.NormalizePlateForSearch("114 ع 98"));
            Assert.Equal("68iran114", IranianPlateHelper.NormalizePlateForSearch("68iran114"));
            Assert.Equal("ع98", IranianPlateHelper.NormalizePlateForSearch("ع98"));
            Assert.Equal("68iran114", IranianPlateHelper.NormalizePlateForSearch("  68 IrAn 114 "));
            Assert.Equal("68iran114", IranianPlateHelper.NormalizePlateForSearch("68 IRAN 114"));

            // Persian, Arabic and English digits normalize identically.
            const string expected = "68ایران114ع98";
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForSearch("۶۸ ایران ۱۱۴ ع ۹۸"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForSearch("68 ایران 114 ع 98"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForSearch("٦٨ ايران ١١٤ ع ٩٨"));
            Assert.Equal(expected, IranianPlateHelper.NormalizePlateForSearch("\u200F۶۸/ایران-۱۱۴|ع_۹۸"));

            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForSearch(null));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForSearch(""));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForSearch(" \t\r\n "));
            Assert.Equal(string.Empty, IranianPlateHelper.NormalizePlateForSearch("||| / - _"));
        }

        [Fact]
        public void Matches_RequiredSearchExamplesAndUnrelatedPlates()
        {
            const string stored = "۶۸ ایران ۱۱۴ ع ۹۸";
            const string storedArabic = "\u200F٦٨-ايران-١١٤-ع-٩٨";

            string[] requiredQueries =
            {
                "ع ۹۸",
                "ع ۱۱۴",
                "۱۱۴ ع",
                "۶۸ ایران",
                "۶۸ ایران ۱۱۴ ع ۹۸",
                "۹۸ ایران ۱۱۴ ع ۶۸",
                "98 ایران 114 ع 68",
                "٩٨ ايران ١١٤ ع ٦٨",
                "114 ع 98",
                "68iran114",
                "ع98",
                " ع ۹۸ ",
                "ع ٩٨",
                "68 ایران 114 ع 98"
            };

            foreach (string query in requiredQueries)
            {
                Assert.True(IranianPlateHelper.Matches(stored, query),
                    $"Expected '{query}' to match '{stored}'.");
                Assert.True(IranianPlateHelper.Matches(storedArabic, query),
                    $"Expected '{query}' to match '{storedArabic}'.");
            }

            // Digit/character/whitespace variants of the stored value are equivalent.
            string[] storedVariants =
            {
                "۶۸ ایران ۱۱۴ ع ۹۸",
                "68 ایران 114 ع 98",
                "٦٨ ايران ١١٤ ع ٩٨",
                "68 IRAN 114 ع 98"
            };

            foreach (string variant in storedVariants)
            {
                Assert.True(IranianPlateHelper.Matches(variant, "ع ۹۸"));
                Assert.True(IranianPlateHelper.Matches(variant, "ع ۱۱۴"));
                Assert.True(IranianPlateHelper.Matches(variant, "68iran114"));
            }

            // Unrelated plates and unrelated components must not match.
            Assert.False(IranianPlateHelper.Matches(stored, "۱۲ ایران ۳۴۵ ب ۶۷"));
            Assert.False(IranianPlateHelper.Matches(stored, "۱۱۵"));
            Assert.False(IranianPlateHelper.Matches(stored, "۶۸ ایران ۱۱۴ ب ۹۸"));
            Assert.False(IranianPlateHelper.Matches("۱۲ ایران ۳۴۵ ب ۶۷", "۶۸ ایران ۱۱۴ ع ۹۸"));

            // Null/empty/whitespace values are safe.
            Assert.False(IranianPlateHelper.Matches(null, "۶۸ ایران"));
            Assert.True(IranianPlateHelper.Matches(null, ""));
            Assert.True(IranianPlateHelper.Matches(null, "   "));
            Assert.True(IranianPlateHelper.Matches(stored, ""));
            Assert.True(IranianPlateHelper.Matches(stored, "   "));
        }

        [Fact]
        public async Task SearchAsync_MatchesAllRequiredPlateQueriesAndPreservesStoredValues()
        {
            var options = CreateOptions();
            const string targetPlate = "\u200F۶۸ ایران ۱۱۴ ع ۹۸";
            const string unrelatedPlate = "\u200F۱۲ ایران ۳۴۵ ب ۶۷";
            var timestamp = new DateTime(2026, 12, 1, 10, 0, 0);

            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);
                context.Vehicles.AddRange(
                    NewVehicle(timestamp, targetPlate, 25000),
                    NewVehicle(timestamp.AddHours(1), unrelatedPlate, 22000),
                    NewVehicle(timestamp.AddHours(2), null, 21000));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            string[] requiredQueries =
            {
                "ع ۹۸",
                "ع ۱۱۴",
                "۱۱۴ ع",
                "۶۸ ایران",
                "۶۸ ایران ۱۱۴ ع ۹۸",
                "۹۸ ایران ۱۱۴ ع ۶۸",
                "98 ایران 114 ع 68",
                "٩٨ ايران ١١٤ ع ٦٨",
                "114 ع 98",
                "68iran114",
                "ع98",
                " ع ۹۸ ",
                "ع ٩٨",
                "68 ایران 114 ع 98"
            };

            foreach (string query in requiredQueries)
            {
                var (items, total) = await repository.SearchAsync(
                    null, null, lineId: null, plate: query,
                    minWeight: null, maxWeight: null, overweight: false);

                Assert.Equal(1, total);
                Assert.Equal(targetPlate, Assert.Single(items).PlateNumber);
            }

            // Clearing the plate filter restores all rows (including null plate).
            foreach (string? blank in new string?[] { null, "", "   " })
            {
                var (items, total) = await repository.SearchAsync(
                    null, null, lineId: null, plate: blank,
                    minWeight: null, maxWeight: null, overweight: false);

                Assert.Equal(3, total);
                Assert.Equal(3, items.Count);
            }

            // Search filtering never modifies the stored plate values.
            await using (var verifyContext = new AppDbContext(options))
            {
                var storedPlates = verifyContext.Vehicles
                    .OrderBy(v => v.Timestamp)
                    .Select(v => v.PlateNumber)
                    .ToList();

                Assert.Equal(new[] { targetPlate, unrelatedPlate, null }, storedPlates);
            }
        }

        [Fact]
        public void BuildPlatePredicateForTerms_TranslatesToSqlServerWithOrAndLike()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=PlateTranslationOnly;Trusted_Connection=True;TrustServerCertificate=True")
                .Options;

            using var context = new AppDbContext(options);
            var method = typeof(SqlRepository).GetMethod(
                "BuildPlatePredicateForTerms",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);

            var terms = new List<string> { "ع114", "114ع" };
            var predicate = (System.Linq.Expressions.Expression<Func<VehicleEntity, bool>>)method!
                .Invoke(null, new object[] { terms })!;

            string sql = context.Vehicles.Where(predicate).ToQueryString();

            Assert.Contains("REPLACE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("COALESCE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("LIKE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(" OR ", sql, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void IranianPlateInput_AcceptsPersianArabicAndEnglishDigitsAndDisplaysStandardFormat()
        {
            RunOnSta(() =>
            {
                using var input = new IranianPlateInput();
                Assert.Equal(RightToLeft.Yes, input.RightToLeft);

                const string expected = "۶۸ ایران ۱۱۴ ع ۹۸";

                input.Text = "۶۸ ایران ۱۱۴ ع ۹۸";
                Assert.Equal(expected, input.Text);

                input.Text = "68 ایران 114 ع 98";
                Assert.Equal(expected, input.Text);

                input.Text = "٦٨ ايران ١١٤ ع ٩٨";
                Assert.Equal(expected, input.Text);

                var part1 = (TextBox)input.Controls.Find("txtPlatePart1", true).Single();
                var part2 = (TextBox)input.Controls.Find("txtPlatePart2", true).Single();
                var letter = (TextBox)input.Controls.Find("txtPlateLetter", true).Single();
                var part3 = (TextBox)input.Controls.Find("txtPlatePart3", true).Single();
                var iran = (Label)input.Controls.Find("lblPlateIran", true).Single();

                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("۱۱۴", part2.Text);
                Assert.Equal("ع", letter.Text);
                Assert.Equal("۹۸", part3.Text);
                Assert.Equal("ایران", iran.Text);
                Assert.Equal(RightToLeft.Yes, part1.RightToLeft);
                Assert.Equal(RightToLeft.Yes, part2.RightToLeft);
                Assert.Equal(RightToLeft.Yes, letter.RightToLeft);
                Assert.Equal(RightToLeft.Yes, part3.RightToLeft);

                Assert.True(part3.Left < letter.Left && letter.Left < part2.Left &&
                            part2.Left < iran.Left && iran.Left < part1.Left,
                    "Sections should render left-to-right as part3, letter, part2, Iran, part1.");

                input.Text = string.Empty;
                Assert.Equal(string.Empty, input.Text);
                Assert.Equal(string.Empty, part1.Text);
                Assert.Equal(string.Empty, part2.Text);
                Assert.Equal(string.Empty, letter.Text);
                Assert.Equal(string.Empty, part3.Text);
            });
        }

        [Fact]
        public void IranianPlateInput_PreservesOtherSectionsWhileEditingAndSanitizesInvalidCharacters()
        {
            RunOnSta(() =>
            {
                using var input = new IranianPlateInput();
                input.Text = "68 ایران 114 ع 98";

                var part1 = (TextBox)input.Controls.Find("txtPlatePart1", true).Single();
                var part2 = (TextBox)input.Controls.Find("txtPlatePart2", true).Single();
                var letter = (TextBox)input.Controls.Find("txtPlateLetter", true).Single();
                var part3 = (TextBox)input.Controls.Find("txtPlatePart3", true).Single();

                // Cursor edit in the middle of a section.
                part2.SelectionStart = 1;
                part2.SelectionLength = 1;
                part2.SelectedText = "۴";

                Assert.Equal("۱۴۴", part2.Text);
                Assert.InRange(part2.SelectionStart, 1, 2);
                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("ع", letter.Text);
                Assert.Equal("۹۸", part3.Text);

                // Invalid characters are dropped while other sections stay intact.
                part2.SelectionStart = 0;
                part2.SelectionLength = 1;
                part2.SelectedText = "x";

                Assert.Equal("۴۴", part2.Text);
                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("ع", letter.Text);
                Assert.Equal("۹۸", part3.Text);

                // Typing/pasting extra digits is capped to the section length.
                part2.Text = "۱۲۳۴";
                Assert.Equal("۱۲۳", part2.Text);
                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("ع", letter.Text);
                Assert.Equal("۹۸", part3.Text);

                // Letter section maps Arabic variants to Persian.
                letter.Text = "ي";
                Assert.Equal("ی", letter.Text);
                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("۱۲۳", part2.Text);
                Assert.Equal("۹۸", part3.Text);
            });
        }

        [Fact]
        public void IranianPlateInput_KeepsLeftToRightVisualOrderRegardlessOfParentRtlAndPreservesFocusOrder()
        {
            RunOnSta(() =>
            {
                foreach ((RightToLeft rtl, bool rtlLayout) in new[]
                {
                    (RightToLeft.Yes, true),
                    (RightToLeft.Yes, false),
                    (RightToLeft.No, false)
                })
                {
                    using var host = new Form
                    {
                        RightToLeft = rtl,
                        RightToLeftLayout = rtlLayout,
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-2000, -2000),
                        Size = new Size(500, 200)
                    };
                    using var input = new IranianPlateInput
                    {
                        Location = new Point(20, 20),
                        Size = new Size(338, 52)
                    };
                    host.Controls.Add(input);
                    host.Show();
                    Application.DoEvents();

                    var part1 = (TextBox)input.Controls.Find("txtPlatePart1", true).Single();
                    var part2 = (TextBox)input.Controls.Find("txtPlatePart2", true).Single();
                    var letter = (TextBox)input.Controls.Find("txtPlateLetter", true).Single();
                    var part3 = (TextBox)input.Controls.Find("txtPlatePart3", true).Single();
                    var iran = (Label)input.Controls.Find("lblPlateIran", true).Single();

                    Assert.True(part3.Left < letter.Left && letter.Left < part2.Left &&
                                part2.Left < iran.Left && iran.Left < part1.Left,
                        $"Unexpected order for parent RightToLeft={rtl}, RightToLeftLayout={rtlLayout}: " +
                        $"part3={part3.Bounds}, letter={letter.Bounds}, part2={part2.Bounds}, " +
                        $"iran={iran.Bounds}, part1={part1.Bounds}");

                    // Focus order stays logical: part1 -> letter -> part2 -> part3.
                    var focusOrder = input.Controls.Cast<Control>()
                        .Where(c => c.TabStop)
                        .OrderBy(c => c.TabIndex)
                        .Select(c => c.Name)
                        .ToArray();
                    Assert.Equal(
                        new[] { "txtPlatePart1", "txtPlateLetter", "txtPlatePart2", "txtPlatePart3" },
                        focusOrder);

                    input.Text = "58 ایران 362 ص 44";
                    Assert.Equal("۵۸ ایران ۳۶۲ ص ۴۴", input.Text);
                    Assert.Equal("۵۸", part1.Text);
                    Assert.Equal("۳۶۲", part2.Text);
                    Assert.Equal("ص", letter.Text);
                    Assert.Equal("۴۴", part3.Text);

                    host.Close();
                }
            });
        }

        [Fact]
        public void IranianPlateInput_KeepsSectionsInsideBoundsAtDifferentSizes()
        {
            RunOnSta(() =>
            {
                using var input = new IranianPlateInput();
                input.Text = "68 ایران 114 ع 98";

                foreach (Size size in new[] { new Size(360, 54), new Size(270, 42), new Size(250, 38) })
                {
                    input.Size = size;
                    input.PerformLayout();

                    var sections = input.Controls.Cast<Control>().OrderBy(c => c.Left).ToArray();
                    Assert.Equal(9, sections.Length);
                    foreach (Control section in sections)
                    {
                        Assert.True(section.Left >= 0 && section.Top >= 0 &&
                                    section.Right <= input.ClientSize.Width &&
                                    section.Bottom <= input.ClientSize.Height,
                            $"Section {section.Name} clipped at {size}: {section.Bounds}, client={input.ClientSize}");
                    }

                    for (int i = 1; i < sections.Length; i++)
                    {
                        Assert.True(sections[i - 1].Right <= sections[i].Left,
                            $"Sections overlap at {size}: {sections[i - 1].Name} and {sections[i].Name}");
                    }
                }
            });
        }

        [Fact]
        public void IranianPlateInput_PasteEditsSingleSectionOrDistributesFullPlate()
        {
            RunOnSta(() =>
            {
                using var input = new IranianPlateInput();
                input.Text = "68 ایران 114 ع 98";

                var part1 = (TextBox)input.Controls.Find("txtPlatePart1", true).Single();
                var part2 = (TextBox)input.Controls.Find("txtPlatePart2", true).Single();
                var letter = (TextBox)input.Controls.Find("txtPlateLetter", true).Single();
                var part3 = (TextBox)input.Controls.Find("txtPlatePart3", true).Single();

                // Single-section paste replaces only the targeted section.
                part2.SelectionStart = 0;
                part2.SelectionLength = part2.Text.Length;
                input.PasteIntoSection(part2, "۱۲۳");

                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("۱۲۳", part2.Text);
                Assert.Equal("ع", letter.Text);
                Assert.Equal("۹۸", part3.Text);

                // Full plate paste is parsed and distributed across all sections.
                input.PasteIntoSection(part2, "۱۲ ایران ۳۴۵ ب ۶۷");

                Assert.Equal("۱۲", part1.Text);
                Assert.Equal("۳۴۵", part2.Text);
                Assert.Equal("ب", letter.Text);
                Assert.Equal("۶۷", part3.Text);
                Assert.Equal("۱۲ ایران ۳۴۵ ب ۶۷", input.Text);

                // Compact paste with Arabic digits is also distributed.
                input.PasteIntoSection(part1, "٦٨ايران١١٤ع٩٨");

                Assert.Equal("۶۸ ایران ۱۱۴ ع ۹۸", input.Text);
            });
        }

        [Fact]
        public void IranianPlateInput_PastingIntoLetterSectionOnlyChangesLetter()
        {
            RunOnSta(() =>
            {
                using var input = new IranianPlateInput();
                input.Text = "68 ایران 114 ع 98";

                var part1 = (TextBox)input.Controls.Find("txtPlatePart1", true).Single();
                var part2 = (TextBox)input.Controls.Find("txtPlatePart2", true).Single();
                var letter = (TextBox)input.Controls.Find("txtPlateLetter", true).Single();
                var part3 = (TextBox)input.Controls.Find("txtPlatePart3", true).Single();

                letter.SelectionStart = 0;
                letter.SelectionLength = letter.Text.Length;
                input.PasteIntoSection(letter, "ك");

                Assert.Equal("ک", letter.Text);
                Assert.Equal("۶۸", part1.Text);
                Assert.Equal("۱۱۴", part2.Text);
                Assert.Equal("۹۸", part3.Text);
            });
        }

        [Fact]
        public void BuildPlatePredicate_TranslatesToSqlServerWithoutExecuting()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=PlateTranslationOnly;Trusted_Connection=True;TrustServerCertificate=True")
                .Options;

            using var context = new AppDbContext(options);
            var method = typeof(SqlRepository).GetMethod(
                "BuildPlatePredicate",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(method);

            var predicate = (System.Linq.Expressions.Expression<Func<VehicleEntity, bool>>)method!
                .Invoke(null, new object[] { "68ایران114ع98" })!;

            string sql = context.Vehicles.Where(predicate).ToQueryString();

            Assert.Contains("REPLACE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("COALESCE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("LIKE", sql, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task SearchAsync_MatchesStoredPlatesWithArabicDigitsSeparatorsAndInvisibleCharacters()
        {
            var options = CreateOptions();
            var timestamp = new DateTime(2026, 12, 1, 10, 0, 0);
            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);
                context.Vehicles.AddRange(
                    NewVehicle(timestamp, "\u200F٦٨-ايران-١١٤-ع-٩٨", 25000),
                    NewVehicle(timestamp.AddHours(1), "\u200F۱۲/ایران/۳۴۵/ب/۶۷", 22000));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            string[] queries =
            {
                "۶۸ ایران ۱۱۴ ع ۹۸",
                "68 ایران 114 ع 98",
                "68|ایران|114|ع|98",
                "۱۱۴ ع",
                "ع ۹۸",
                "۶۸ ایران"
            };

            foreach (string query in queries)
            {
                var (items, total) = await repository.SearchAsync(
                    null, null, lineId: null, plate: query,
                    minWeight: null, maxWeight: null, overweight: false);

                Assert.Equal(1, total);
                Assert.Equal("\u200F٦٨-ايران-١١٤-ع-٩٨", Assert.Single(items).PlateNumber);
            }

            var (partialItems, partialTotal) = await repository.SearchAsync(
                null, null, lineId: null, plate: "۳۴۵ ب",
                minWeight: null, maxWeight: null, overweight: false);
            Assert.Equal(1, partialTotal);
            Assert.Equal("\u200F۱۲/ایران/۳۴۵/ب/۶۷", Assert.Single(partialItems).PlateNumber);
        }

        [Fact]
        public async Task SearchAsync_AppliesAllActiveFiltersWithAndAndIgnoresEmptyFilters()
        {
            var options = CreateOptions();
            var day1 = new DateTime(2026, 12, 1, 0, 0, 0);
            var day2 = new DateTime(2026, 12, 2, 0, 0, 0);
            var day2End = new DateTime(2026, 12, 2, 23, 59, 59);

            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);

                var vehicleA = NewVehicle(new DateTime(2026, 12, 1, 10, 0, 0),
                    "\u200F۶۸ ایران ۱۱۴ ع ۹۸", 25000, lineId: 1);
                vehicleA.Axles.Add(new AxleEntity { AxleIndex = 1, Weight = 12000 });
                vehicleA.Axles.Add(new AxleEntity { AxleIndex = 2, Weight = 13000 });

                context.Vehicles.AddRange(
                    vehicleA,
                    NewVehicle(new DateTime(2026, 12, 1, 12, 0, 0),
                        "\u200F۶۸ ایران ۱۱۴ ع ۹۹", 35000, overweight: 1000, lineId: 1),
                    NewVehicle(new DateTime(2026, 12, 2, 10, 0, 0),
                        "\u200F۱۲ ایران ۳۴۵ ب ۶۷", 22000, lineId: 2),
                    NewVehicle(new DateTime(2026, 12, 1, 11, 0, 0),
                        "\u200F۱۱ ایران ۲۴۴ س ۱۸", 28000, overweight: 500, lineId: 2),
                    NewVehicle(new DateTime(2026, 12, 1, 13, 0, 0),
                        null, 24000, lineId: 1));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));

            // All filters empty/unselected: nothing restricts the result set.
            var all = await Search(repository, null, null, null, "", null, null, false, false);
            Assert.Equal(5, all.Total);
            Assert.Equal(5, all.Items.Select(x => x.Id).Distinct().Count());

            var blankPlate = await Search(repository, null, null, 0, "   |||   ", null, null, false, false);
            Assert.Equal(5, blankPlate.Total);

            // Plate only (Persian and English digits / different separators).
            var plateOnly = await Search(repository, null, null, null, "68 ایران 114 ع 98", null, null, false, false);
            Assert.Equal(1, plateOnly.Total);
            Assert.Equal("۶۸ | ایران | ۱۱۴ | ع | ۹۸", IranianPlateHelper.FormatDisplay(plateOnly.Items[0].PlateNumber));

            // Partial plate searches.
            var partial114 = await Search(repository, null, null, null, "۱۱۴ ع", null, null, false, false);
            Assert.Equal(2, partial114.Total);

            var partialLetter98 = await Search(repository, null, null, null, "ع ۹۸", null, null, false, false);
            Assert.Equal(1, partialLetter98.Total);

            var partial68Iran = await Search(repository, null, null, null, "۶۸ ایران", null, null, false, false);
            Assert.Equal(2, partial68Iran.Total);

            // Weight only: min-only, max-only and full range.
            var minOnly = await Search(repository, null, null, null, "", 25000, null, false, false);
            Assert.Equal(3, minOnly.Total);
            Assert.All(minOnly.Items, x => Assert.True(x.TotalWeight >= 25000));

            var maxOnly = await Search(repository, null, null, null, "", null, 24000, false, false);
            Assert.Equal(2, maxOnly.Total);
            Assert.All(maxOnly.Items, x => Assert.True(x.TotalWeight <= 24000));

            var weightRange = await Search(repository, null, null, null, "", 20000, 30000, false, false);
            Assert.Equal(4, weightRange.Total);
            Assert.All(weightRange.Items, x => Assert.InRange(x.TotalWeight!.Value, 20000, 30000));

            // Date range only.
            var dateOnly = await Search(repository, day1, day2.AddSeconds(-1), null, "", null, null, false, false);
            Assert.Equal(4, dateOnly.Total);

            var fromOnly = await Search(repository, day2, null, null, "", null, null, false, false);
            Assert.Equal(1, fromOnly.Total);
            Assert.Equal(22000, fromOnly.Items[0].TotalWeight);

            var toOnly = await Search(repository, null, new DateTime(2026, 12, 1, 10, 30, 0), null, "", null, null, false, false);
            Assert.Equal(1, toOnly.Total);
            Assert.Equal(25000, toOnly.Items[0].TotalWeight);

            // Plate AND weight.
            var plateAndWeight = await Search(repository, null, null, null, "۶۸ ایران", 30000, null, false, false);
            Assert.Equal(1, plateAndWeight.Total);
            Assert.Equal(35000, plateAndWeight.Items[0].TotalWeight);

            // Plate AND date range.
            var plateAndDate = await Search(repository, day2, day2End, null, "۱۲ ایران", null, null, false, false);
            Assert.Equal(1, plateAndDate.Total);
            Assert.Equal(22000, plateAndDate.Items[0].TotalWeight);

            // Min AND max weight.
            var minAndMax = await Search(repository, null, null, null, "", 23000, 26000, false, false);
            Assert.Equal(2, minAndMax.Total);
            Assert.All(minAndMax.Items, x => Assert.InRange(x.TotalWeight!.Value, 23000, 26000));

            // Plate AND min weight AND max weight AND date range.
            var combined = await Search(repository, day1, day1.AddHours(23), null,
                "۶۸ ایران ۱۱۴ ع ۹۸", 20000, 30000, false, false);
            Assert.Equal(1, combined.Total);
            var match = Assert.Single(combined.Items);
            Assert.Equal(25000, match.TotalWeight);
            Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0), match.Timestamp);

            // Combined filter where one condition excludes the matching plate.
            var combinedNoMatch = await Search(repository, day2, day2End, null,
                "۶۸ ایران ۱۱۴ ع ۹۸", 20000, 30000, false, false);
            Assert.Equal(0, combinedNoMatch.Total);
            Assert.Empty(combinedNoMatch.Items);

            // Line, overweight and hasPlate filters combine with AND as well.
            var lineOnly = await Search(repository, null, null, 2, "", null, null, false, false);
            Assert.Equal(2, lineOnly.Total);

            var lineZeroIgnored = await Search(repository, null, null, 0, "", null, null, false, false);
            Assert.Equal(5, lineZeroIgnored.Total);

            var overweightOnly = await Search(repository, null, null, null, "", null, null, true, false);
            Assert.Equal(2, overweightOnly.Total);

            var plateAndOverweight = await Search(repository, null, null, null, "۶۸ ایران", null, null, true, false);
            Assert.Equal(1, plateAndOverweight.Total);
            Assert.Equal(35000, plateAndOverweight.Items[0].TotalWeight);

            var hasPlateOnly = await Search(repository, null, null, null, "", null, null, false, true);
            Assert.Equal(4, hasPlateOnly.Total);

            var allFilters = await Search(repository, day1, day1.AddHours(23), 1,
                "۶۸ ایران ۱۱۴ ع ۹۹", 30000, 40000, true, true);
            Assert.Equal(1, allFilters.Total);
            Assert.Equal(35000, allFilters.Items[0].TotalWeight);

            // No matching records.
            var noMatch = await Search(repository, null, null, null, "۹۹ ایران ۹۹۹ ع ۹۹", null, null, false, false);
            Assert.Equal(0, noMatch.Total);
            Assert.Empty(noMatch.Items);
        }

        [Fact]
        public async Task SearchAsync_NoMatchingRecordsWhenMinExceedsMax()
        {
            var options = CreateOptions();
            await using (var context = new AppDbContext(options))
            {
                await context.Database.EnsureCreatedAsync();
                context.Vehicles.RemoveRange(context.Vehicles);
                context.Vehicles.Add(NewVehicle(new DateTime(2026, 12, 1, 10, 0, 0), "۶۸ ایران ۱۱۴ ع ۹۸", 25000));
                await context.SaveChangesAsync();
            }

            var repository = new SqlRepository(new TestDbContextFactory(options));
            var result = await Search(repository, null, null, null, "", 30000, 20000, false, false);

            Assert.Equal(0, result.Total);
            Assert.Empty(result.Items);
        }

        [Fact]
        public void VehicleReportForm_UsesIranianPlateInputAndLargeWeightRange()
        {
            RunOnSta(() =>
            {
                var options = CreateOptions();
                using (var context = new AppDbContext(options))
                {
                    context.Database.EnsureCreated();
                    context.Vehicles.Add(NewVehicle(
                        new DateTime(2026, 12, 1, 10, 0, 0),
                        "\u200F۶۸ ایران ۱۱۴ ع ۹۸", 25000));
                    context.SaveChanges();
                }

                var repository = new SqlRepository(new TestDbContextFactory(options));
                using var form = new VehicleReportForm(repository, new StubPlateRecognitionService());

                form.Show();
                Application.DoEvents();

                var plate = Assert.IsType<IranianPlateInput>(form.Controls.Find("txtPlate", true).Single());
                var minWeight = Assert.IsType<NumericUpDown>(form.Controls.Find("nudMinWeight", true).Single());
                var maxWeight = Assert.IsType<NumericUpDown>(form.Controls.Find("nudMaxWeight", true).Single());
                var group = Assert.IsType<GroupBox>(form.Controls.Find("grpFilters", true).Single());

                Assert.Equal(RightToLeft.Yes, plate.RightToLeft);
                Assert.True(plate.Left >= 0 && plate.Right <= group.ClientSize.Width,
                    $"plate bounds={plate.Bounds}, group={group.ClientSize}");
                Assert.True(minWeight.Maximum >= 1000000m);
                Assert.True(maxWeight.Maximum >= 1000000m);

                // فرم و فیلترها کاملاً فارسی و راست‌به‌چپ هستند.
                Assert.Equal(RightToLeft.Yes, form.RightToLeft);
                Assert.True(form.RightToLeftLayout);
                Assert.Equal("گزارش خودروها", form.Text);
                Assert.Equal(RightToLeft.Yes, group.RightToLeft);
                Assert.Equal("فیلترها", group.Text);
                Assert.Equal("از تاریخ", form.Controls.Find("fromLabel", true).Single().Text);
                Assert.Equal("تا تاریخ", form.Controls.Find("toLabel", true).Single().Text);
                Assert.Equal("خط", form.Controls.Find("lineLabel", true).Single().Text);
                Assert.Equal("شماره پلاک", form.Controls.Find("plateLabel", true).Single().Text);
                Assert.Equal("حداقل وزن", form.Controls.Find("minWeightLabel", true).Single().Text);
                Assert.Equal("حداکثر وزن", form.Controls.Find("maxWeightLabel", true).Single().Text);
                Assert.Equal("جستجو", form.Controls.Find("btnSearch", true).Single().Text);
                Assert.Equal("خروجی اکسل", form.Controls.Find("btnExcel", true).Single().Text);
                Assert.Equal("خودروهای اضافه‌بار", form.Controls.Find("chkOverweight", true).Single().Text);
                Assert.Equal("نمایش تصویر پلاک", form.Controls.Find("chkPlateImage", true).Single().Text);
                Assert.Equal("فقط خودروهای دارای پلاک", form.Controls.Find("chkHasPlate", true).Single().Text);

                // چیدمان RTL فیلترها: «از تاریخ» سمت راست و «تا تاریخ» سمت چپ آن است.
                var fromDate = form.Controls.Find("dtFrom", true).Single();
                var toDate = form.Controls.Find("dtTo", true).Single();
                Assert.True(toDate.Right < fromDate.Left,
                    $"Expected RTL date order: from={fromDate.Bounds}, to={toDate.Bounds}");
                Assert.True(minWeight.Right > maxWeight.Right,
                    "Expected minimum weight on the RTL primary (right) side.");

                var filterControls = group.Controls.Cast<Control>().ToArray();
                foreach (Control control in filterControls)
                {
                    Assert.True(control.Left >= 0 && control.Top >= 0 &&
                                control.Right <= group.ClientSize.Width &&
                                control.Bottom <= group.ClientSize.Height,
                        $"{control.Name} bounds={control.Bounds}, group={group.ClientSize}");
                }

                for (int i = 0; i < filterControls.Length; i++)
                {
                    for (int j = i + 1; j < filterControls.Length; j++)
                    {
                        Assert.False(filterControls[i].Bounds.IntersectsWith(filterControls[j].Bounds),
                            $"{filterControls[i].Name} overlaps {filterControls[j].Name}: " +
                            $"{filterControls[i].Bounds} / {filterControls[j].Bounds}");
                    }
                }

                // بخش‌های بصری پلاک: ترتیب استاندارد، رنگ‌های متمایز، حاشیه‌های نمایان و بدون بریدگی.
                var part1 = (TextBox)plate.Controls.Find("txtPlatePart1", true).Single();
                var part2 = (TextBox)plate.Controls.Find("txtPlatePart2", true).Single();
                var letter = (TextBox)plate.Controls.Find("txtPlateLetter", true).Single();
                var part3 = (TextBox)plate.Controls.Find("txtPlatePart3", true).Single();
                var iran = (Label)plate.Controls.Find("lblPlateIran", true).Single();

                Assert.Equal(Color.White, plate.BackColor);
                Assert.Equal(Color.White, part1.BackColor);
                Assert.Equal(Color.White, part2.BackColor);
                Assert.Equal(Color.White, part3.BackColor);
                Assert.NotEqual(Color.White, iran.BackColor);
                Assert.True(iran.BackColor.G > iran.BackColor.R && iran.BackColor.G > iran.BackColor.B,
                    $"Iran section should be green, got {iran.BackColor}.");
                Assert.Equal(Color.White, iran.ForeColor);
                Assert.NotEqual(Color.White, letter.BackColor);
                Assert.NotEqual(iran.BackColor, letter.BackColor);
                Assert.Equal(BorderStyle.FixedSingle, iran.BorderStyle);
                Assert.Equal(BorderStyle.FixedSingle, part1.BorderStyle);
                Assert.Equal(BorderStyle.FixedSingle, part2.BorderStyle);
                Assert.Equal(BorderStyle.FixedSingle, letter.BorderStyle);
                Assert.Equal(BorderStyle.FixedSingle, part3.BorderStyle);
                Assert.Equal(HorizontalAlignment.Center, part1.TextAlign);
                Assert.Equal(HorizontalAlignment.Center, part2.TextAlign);
                Assert.Equal(HorizontalAlignment.Center, letter.TextAlign);
                Assert.Equal(HorizontalAlignment.Center, part3.TextAlign);
                Assert.Equal(ContentAlignment.MiddleCenter, iran.TextAlign);
                Assert.True(part3.Left < letter.Left && letter.Left < part2.Left &&
                            part2.Left < iran.Left && iran.Left < part1.Left,
                    "Plate sections should render left-to-right as part3, letter, part2, Iran, part1.");

                var plateSections = plate.Controls.Cast<Control>().OrderBy(c => c.Left).ToArray();
                foreach (Control section in plateSections)
                {
                    Assert.True(section.Left >= 0 && section.Top >= 0 &&
                                section.Right <= plate.ClientSize.Width &&
                                section.Bottom <= plate.ClientSize.Height,
                        $"Plate section {section.Name} is clipped: {section.Bounds}, plate={plate.ClientSize}");
                }

                for (int i = 1; i < plateSections.Length; i++)
                {
                    Assert.True(plateSections[i - 1].Right <= plateSections[i].Left,
                        $"Plate sections overlap: {plateSections[i - 1].Name} and {plateSections[i].Name}");
                }

                // ستون‌های جدول فارسی، RTL و با عرض خوانا (اسکرول افقی به‌جای فشردگی).
                var grid = Assert.IsType<DataGridView>(form.Controls.Find("dgvVehicles", true).Single());
                Assert.Equal(RightToLeft.Yes, grid.RightToLeft);
                Assert.Equal(DataGridViewAutoSizeColumnsMode.None, grid.AutoSizeColumnsMode);
                Assert.Equal(23, grid.Columns.Count);
                Assert.Equal("ردیف", grid.Columns["Id"]!.HeaderText);
                Assert.Equal("تصویر پلاک", grid.Columns["PlateImage"]!.HeaderText);
                Assert.Equal("شماره پلاک", grid.Columns["PlateNumber"]!.HeaderText);
                Assert.Equal("سرعت", grid.Columns["Speed"]!.HeaderText);
                Assert.Equal("خط", grid.Columns["LineName"]!.HeaderText);
                Assert.Equal("تعداد محور", grid.Columns["AxleCount"]!.HeaderText);
                Assert.Equal("وزن محور ۱ (kg)", grid.Columns["W1"]!.HeaderText);
                Assert.Equal("وزن کل (kg)", grid.Columns["TotalWeight"]!.HeaderText);
                Assert.Equal("فاصله ۱-۲ (m)", grid.Columns["Axle12"]!.HeaderText);
                Assert.Equal("ADC ۱", grid.Columns["ADC1"]!.HeaderText);
                Assert.Equal("تاریخ و زمان", grid.Columns["Timestamp"]!.HeaderText);
                Assert.True(grid.Columns["Id"]!.Frozen && grid.Columns["PlateImage"]!.Frozen &&
                            grid.Columns["PlateNumber"]!.Frozen);
                Assert.True(grid.Columns.Cast<DataGridViewColumn>().All(c => c.Width >= 60),
                    "Every grid column should keep a readable minimum width.");
                Assert.True(grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.Width) > grid.ClientSize.Width,
                    "Wide report grid should use horizontal scrolling instead of squeezing columns.");

                // نوار صفحه‌بندی در یک ردیف، با ترتیب RTL و برچسب‌های فارسی.
                var pager = Assert.IsType<Panel>(form.Controls.Find("_pager", true).Single());
                var btnFirst = Assert.IsType<Button>(pager.Controls.Find("_btnFirst", true).Single());
                var btnPrev = Assert.IsType<Button>(pager.Controls.Find("_btnPrev", true).Single());
                var btnNext = Assert.IsType<Button>(pager.Controls.Find("_btnNext", true).Single());
                var btnLast = Assert.IsType<Button>(pager.Controls.Find("_btnLast", true).Single());
                var pageInfo = Assert.IsType<Label>(pager.Controls.Find("_lblPageInfo", true).Single());
                var pageSize = Assert.IsType<ComboBox>(pager.Controls.Find("_cmbPageSize", true).Single());

                Assert.Equal("اول", btnFirst.Text);
                Assert.Equal("قبلی", btnPrev.Text);
                Assert.Equal("بعدی", btnNext.Text);
                Assert.Equal("آخر", btnLast.Text);
                Assert.Contains("صفحه", pageInfo.Text);
                Assert.True(btnFirst.Width == btnPrev.Width && btnPrev.Width == btnNext.Width &&
                            btnNext.Width == btnLast.Width);
                Assert.True(btnFirst.Left >= btnPrev.Right &&
                            btnPrev.Left >= pageInfo.Right &&
                            pageInfo.Left >= pageSize.Right &&
                            pageSize.Left >= btnNext.Right &&
                            btnNext.Left >= btnLast.Right,
                    "Pager controls should stay on one row in RTL order without overlap.");

                var pagerItems = new Control[] { btnFirst, btnPrev, pageInfo, pageSize, btnNext, btnLast };
                foreach (Control item in pagerItems)
                {
                    Assert.True(item.Left >= 0 && item.Top >= 0 &&
                                item.Right <= pager.ClientSize.Width &&
                                item.Bottom <= pager.ClientSize.Height,
                        $"Pager item {item.Name} is clipped: {item.Bounds}, pager={pager.ClientSize}");
                }

                // راهنمای ابزار فارسی است.
                var toolTip = Assert.IsType<ToolTip>(
                    typeof(VehicleReportForm)
                        .GetField("_toolTip", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(form));
                var searchButton = Assert.IsType<Button>(form.Controls.Find("btnSearch", true).Single());
                Assert.Equal("جستجو با فیلترهای انتخاب‌شده", toolTip.GetToolTip(searchButton));
                Assert.Contains("پلاک", toolTip.GetToolTip(plate));

                plate.Text = "68 ایران 114 ع 98";
                Assert.Equal("۶۸ ایران ۱۱۴ ع ۹۸", plate.Text);

                minWeight.Value = 20000;
                maxWeight.Value = 30000;
                Assert.Equal(20000m, minWeight.Value);
                Assert.Equal(30000m, maxWeight.Value);

                form.Close();
            });
        }

        [Fact]
        public void VehicleReportForm_DisplaysNormalizedPlatesLeftToRightAndKeepsRawDatabaseValue()
        {
            RunOnSta(() =>
            {
                var options = CreateOptions();
                const string rawPlate = "\u200F۶۸ ایران ۱۱۴ ع ۹۸";
                var timestamp = DateTime.Now.AddHours(-1);

                using (var context = new AppDbContext(options))
                {
                    context.Database.EnsureCreated();
                    context.Vehicles.RemoveRange(context.Vehicles);
                    context.Vehicles.Add(NewVehicle(timestamp, rawPlate, 25000));
                    context.SaveChanges();
                }

                var repository = new SqlRepository(new TestDbContextFactory(options));
                using var form = new VehicleReportForm(repository, new StubPlateRecognitionService());
                form.Show();
                Application.DoEvents();

                var grid = Assert.IsType<DataGridView>(form.Controls.Find("dgvVehicles", true).Single());
                var search = Assert.IsType<Button>(form.Controls.Find("btnSearch", true).Single());
                Assert.Equal("PlateNumberDisplay", grid.Columns["PlateNumber"]!.DataPropertyName);

                search.PerformClick();
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while (grid.Rows.Count == 0 && DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Application.DoEvents();

                Assert.Equal(1, grid.Rows.Count);
                var cell = grid.Rows[0].Cells["PlateNumber"];
                Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸", cell.Value);
                Assert.Equal("۹۸ ایران ۱۱۴ ع ۶۸", cell.FormattedValue);
                Assert.Equal(
                    "\u202A۹۸\u200E ایران\u200E ۱۱۴\u200E ع\u200E ۶۸\u202C",
                    VehicleReportForm.BuildLeftToRightPlatePaintText(cell.FormattedValue?.ToString() ?? string.Empty));

                var exportTable = form.ToDataTable(new List<VehicleWeightMeasurementSystemDemo.Reports.VehicleReportDto>
                {
                    new()
                    {
                        Id = 1,
                        Timestamp = timestamp,
                        PlateNumber = "\u200F۵۸ ایران ۳۶۲ ص ۴۴",
                        LineName = "Line1",
                        Speed = 60,
                        TotalWeight = 10000,
                        AxleCount = 2
                    }
                });
                Assert.Equal("\u200F۵۸ ایران ۳۶۲ ص ۴۴", exportTable.Rows[0]["شماره پلاک"]);

                // Display formatting never changes the stored database value.
                using (var verifyContext = new AppDbContext(options))
                {
                    Assert.Equal(rawPlate, verifyContext.Vehicles.Single().PlateNumber);
                }

                form.Close();
            });
        }

        private static async Task<(List<VehicleWeightMeasurementSystemDemo.Reports.VehicleReportDto> Items, int Total)>
            Search(
                SqlRepository repository,
                DateTime? from,
                DateTime? to,
                int? lineId,
                string? plate,
                double? minWeight,
                double? maxWeight,
                bool overweight,
                bool hasPlate)
        {
            var result = await repository.SearchAsync(
                from, to, lineId, plate, minWeight, maxWeight, overweight,
                page: 1, pageSize: 100, hasPlate: hasPlate);
            return (result.Items, result.TotalCount);
        }

        private static VehicleEntity NewVehicle(
            DateTime timestamp,
            string? plate,
            double weight,
            double overweight = 0,
            int lineId = 1) => new()
        {
            Timestamp = timestamp,
            PlateNumber = plate,
            LineId = lineId,
            Speed = 60,
            TotalWeight = weight,
            TotalOverWeight = overweight,
            MaxAllowedWeightForClass = 44000,
            MaxAllowedSpeedForClass = 110
        };

        private static DbContextOptions<AppDbContext> CreateOptions()
        {
            return new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"PlateFilter_{Guid.NewGuid():N}")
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
}
