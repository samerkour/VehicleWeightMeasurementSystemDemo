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
}
