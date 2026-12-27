using VehicleWeightMeasurementSystem.Web.Services.Reporting;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class PersianPlateHelperTests
{
    private const string StoredPlate = "۶۸ ایران ۱۱۴ ع ۹۸";

    [Fact]
    public void BuildSearchTokens_NormalizesDigitsLettersAndSplitsSections()
    {
        Assert.Equal(
            new[] { "68", "ایران", "114", "ع", "98" },
            PersianPlateHelper.BuildSearchTokens("  68 ايران ١١٤ ع ۹۸  "));

        Assert.Equal(
            new[] { "68", "ایران", "114", "ع", "98" },
            PersianPlateHelper.BuildSearchTokens("68|IRAN|114|ع|98"));

        Assert.Equal(
            new[] { "68", "ایران", "114", "ع", "98" },
            PersianPlateHelper.BuildSearchTokens("۶۸ایران۱۱۴ع۹۸"));

        Assert.Equal(
            new[] { "114", "ع", "98", "68", "ایران" },
            PersianPlateHelper.BuildSearchTokens("۱۱۴ع۹۸۶۸ایران"));

        Assert.Empty(PersianPlateHelper.BuildSearchTokens(" | / - _ "));
        Assert.Empty(PersianPlateHelper.BuildSearchTokens(null));
    }

    [Theory]
    [InlineData("۶۸")]
    [InlineData("۱۱۴")]
    [InlineData("ع")]
    [InlineData("۹۸")]
    [InlineData("۱۱۴ ع")]
    [InlineData("ع ۹۸")]
    [InlineData("۹۸ ع")]
    [InlineData("ع ۱۱۴")]
    [InlineData("۶۸ ایران")]
    [InlineData("۶۸ ایران ۱۱۴")]
    [InlineData("۶۸ ایران ۱۱۴ ع ۹۸")]
    [InlineData("۱۱۴ ع ۹۸ ۶۸ ایران")]
    [InlineData("68 IRAN 114 ع 98")]
    [InlineData("۶۸|ایران|۱۱۴|ع|۹۸")]
    [InlineData("۶۸ایران۱۱۴ع۹۸")]
    [InlineData("۱۱۴ع۹۸۶۸ایران")]
    [InlineData("ع۹۸")]
    [InlineData("۱۱۴ع")]
    [InlineData("   ")]
    public void MatchesStoredPlate_SupportsPartialSeparatorsDigitsAndAnySectionOrder(string query)
    {
        Assert.True(PersianPlateHelper.MatchesStoredPlate(StoredPlate, query));
    }

    [Theory]
    [InlineData("۶۸ ایران ۱۱۴ ع ۹۸")]
    [InlineData("۱۱۴ ع ۹۸ ۶۸ ایران")]
    [InlineData("68|ايران|114|ع|98")]
    [InlineData("68 - IRAN - 114 - ع - 98")]
    public void MatchesStoredPlate_NormalizesStoredArabicDigitsAndSeparators(string query)
    {
        const string stored = "\u200F۶۸/ایران/١١٤/ع/۹٨";
        Assert.True(PersianPlateHelper.MatchesStoredPlate(stored, query));
    }

    [Theory]
    [InlineData("۶۸ ایران ۱۱۴ ع ۹۹")]
    [InlineData("۱۲ ایران ۳۴۵ ب ۶۷")]
    [InlineData("۶۸ ۹۹")]
    public void MatchesStoredPlate_RejectsNonMatchingPlates(string query)
    {
        Assert.False(PersianPlateHelper.MatchesStoredPlate(StoredPlate, query));
    }

    [Fact]
    public void ExtractPlateSections_UsesCorrectStoredPositions()
    {
        var sections = PersianPlateHelper.ExtractPlateSections(StoredPlate);
        Assert.Equal("68", sections.Part1);
        Assert.Equal("ع", sections.Letter);
        Assert.Equal("114", sections.Part2);
        Assert.Equal("98", sections.Part3);

        var arabic = PersianPlateHelper.ExtractPlateSections("\u200F۶۸/ایران/١١٤/ي/٩٨");
        Assert.Equal("68", arabic.Part1);
        Assert.Equal("ی", arabic.Letter);
        Assert.Equal("114", arabic.Part2);
        Assert.Equal("98", arabic.Part3);

        Assert.True(PersianPlateHelper.ExtractPlateSections("").IsEmpty);
        Assert.True(PersianPlateHelper.ExtractPlateSections("123").IsEmpty);
    }

    [Fact]
    public void NormalizeSectionQuery_NormalizesDigitsLettersAndSeparators()
    {
        Assert.Equal("68", PersianPlateHelper.NormalizeSectionQuery(" ۶۸ "));
        Assert.Equal("68", PersianPlateHelper.NormalizeSectionQuery("٦٨"));
        Assert.Equal("114", PersianPlateHelper.NormalizeSectionQuery("١-١٤"));
        Assert.Equal("98", PersianPlateHelper.NormalizeSectionQuery("۹/۸"));
        Assert.Equal("ی", PersianPlateHelper.NormalizeSectionQuery(" ي "));
        Assert.Equal("ک", PersianPlateHelper.NormalizeSectionQuery("ك"));
        Assert.Equal(string.Empty, PersianPlateHelper.NormalizeSectionQuery(" | / - _ "));
        Assert.Equal(string.Empty, PersianPlateHelper.NormalizeSectionQuery(null));
    }

    [Theory]
    [InlineData("۹۸", null, null, null)]
    [InlineData("9", null, null, null)]
    [InlineData("8", null, null, null)]
    [InlineData("٩٨", null, null, null)]
    [InlineData(null, "ع", null, null)]
    [InlineData(null, null, "۱۱۴", null)]
    [InlineData(null, null, "11", null)]
    [InlineData(null, null, "4", null)]
    [InlineData(null, null, "١-١٤", null)]
    [InlineData(null, null, null, "۶۸")]
    [InlineData(null, null, null, "6")]
    [InlineData(null, null, null, "8")]
    [InlineData(null, null, null, "٦/٨")]
    [InlineData("۹۸", "ع", "۱۱۴", "۶۸")]
    [InlineData("۹۸", null, "۱۱۴", null)]
    [InlineData(null, "ع", null, "۶۸")]
    [InlineData("  ", "   ", "\t", "\n")]
    public void MatchesPlateSections_MatchesPopulatedSectionsIndependently(
        string? part1,
        string? letter,
        string? part2,
        string? part3)
    {
        Assert.True(PersianPlateHelper.MatchesPlateSections(StoredPlate, part1, letter, part2, part3));
    }

    [Theory]
    [InlineData("۱۱۴", null, null, null)]
    [InlineData("۱۹۸", null, null, null)]
    [InlineData(null, null, "۶۸", null)]
    [InlineData(null, null, null, "۱۱۴")]
    [InlineData("۶۸", null, null, null)]
    [InlineData(null, null, null, "۹۸")]
    [InlineData("۹۸", null, "۳۴۵", null)]
    [InlineData("۱۲", null, "۱۱۴", null)]
    [InlineData("۹۸", "ب", null, null)]
    [InlineData("۹۸", "ع", "۱۱۴", "۶۷")]
    [InlineData("۹۸", null, null, "۹۹")]
    public void MatchesPlateSections_RejectsValuesFromOtherSectionsOrMismatches(
        string? part1,
        string? letter,
        string? part2,
        string? part3)
    {
        Assert.False(PersianPlateHelper.MatchesPlateSections(StoredPlate, part1, letter, part2, part3));
    }

    [Fact]
    public void MatchesPlateSections_SwapsFirstAndLastNumericSearchSections()
    {
        Assert.True(PersianPlateHelper.MatchesPlateSections(StoredPlate, "۹۸", "ع", "۱۱۴", "۶۸"));
        Assert.True(PersianPlateHelper.MatchesPlateSections(StoredPlate, "98", "ع", "114", "68"));
        Assert.False(PersianPlateHelper.MatchesPlateSections(StoredPlate, "۶۸", "ع", "۱۱۴", "۹۸"));
        Assert.False(PersianPlateHelper.MatchesPlateSections(StoredPlate, "۶۸", null, null, null));
        Assert.False(PersianPlateHelper.MatchesPlateSections(StoredPlate, null, null, null, "۹۸"));
    }

    [Fact]
    public void MatchesPlateSections_NormalizesArabicLetterVariantsAndHandlesBlankStoredPlate()
    {
        Assert.True(PersianPlateHelper.MatchesPlateSections("۶۸ ایران ۱۱۴ ي ۹۸", null, "ی", null, null));
        Assert.True(PersianPlateHelper.MatchesPlateSections("۶۸ ایران ۱۱۴ ي ۹۸", null, "ي", null, null));
        Assert.True(PersianPlateHelper.MatchesPlateSections("۶۸ ایران ۱۱۴ ك ۹۸", null, "ک", null, null));
        Assert.False(PersianPlateHelper.MatchesPlateSections("", null, "ع", null, null));
        Assert.True(PersianPlateHelper.MatchesPlateSections("", null, " ", null, null));
    }

    [Theory]
    [InlineData("\u200F۵۸ ایران ۳۶۲ ص ۴۴")]
    [InlineData("۵۸ ایران ۳۶۲ ص ۴۴")]
    [InlineData("58 ایران 362 ص 44")]
    [InlineData("58 IRAN 362 ص 44")]
    [InlineData("\u200F۵۸/ايران/٣٦٢/ص/٤٤")]
    [InlineData("۵۸ایران۳۶۲ص۴۴")]
    [InlineData("۵۸ ۳۶۲ ص ۴۴")]
    [InlineData("۵۸ ایران ۴۴ ص ۳۶۲")]
    [InlineData("۵۸ ایران ۳۶۲ ۴۴ ص")]
    public void NormalizeDisplay_UsesCanonicalSectionOrderPersianDigitsAndSingleSpaces(string input)
    {
        var display = PersianPlateHelper.NormalizeDisplay(input);

        Assert.Equal("۵۸ ایران ۳۶۲ ص ۴۴", display);
        Assert.DoesNotContain("  ", display);
        Assert.NotEqual("۵۸ ایران ۴۴ ص ۳۶۲", display);
        Assert.Equal(
            new[] { "۵۸", "ایران", "۳۶۲", "ص", "۴۴" },
            display.Split(' '));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("\u200F", "")]
    [InlineData("۵۸ ایران", "۵۸ ایران")]
    [InlineData("۵۸ ایران ۳۶۲", "۵۸ ایران ۳۶۲")]
    [InlineData("۵۸ ایران ۳۶۲ ص", "۵۸ ایران ۳۶۲ ص")]
    [InlineData("۵۸ ایران ص ۴۴", "۵۸ ایران ص ۴۴")]
    [InlineData("۵۸", "۵۸")]
    [InlineData("۱۲۳", "۱۲۳")]
    public void NormalizeDisplay_HandlesNullAndIncompletePlatesWithoutExtraSpaces(string? input, string expected)
    {
        var display = PersianPlateHelper.NormalizeDisplay(input);

        Assert.Equal(expected, display);
        Assert.DoesNotContain("  ", display);
        Assert.DoesNotContain("—", display);
        Assert.DoesNotContain("null", display, StringComparison.OrdinalIgnoreCase);
    }
}
