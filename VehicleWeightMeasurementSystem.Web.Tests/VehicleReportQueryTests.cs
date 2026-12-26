using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;
using VehicleWeightMeasurementSystem.Web.Services;
using VehicleWeightMeasurementSystem.Web.Services.Reporting;
using Xunit;

namespace VehicleWeightMeasurementSystem.Web.Tests;

public sealed class VehicleReportQueryTests
{
    private const string StoredPlate = "۶۸ ایران ۱۱۴ ع ۹۸";
    private const string ArabicStoredPlate = "\u200F۶۸/ايران/١١٤/ع/٩٨";
    private const string OtherPlate = "۱۲ ایران ۳۴۵ ب ۶۷";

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
    [InlineData("۶۸|ایران|۱۱۴|ع|۹۸")]
    [InlineData("۶۸ایران۱۱۴ع۹۸")]
    [InlineData("۱۱۴ع۹۸۶۸ایران")]
    public async Task SearchAsync_FiltersByIndependentPlateTokensInAnyOrder(string plate)
    {
        using var database = new SqliteTestDatabase();
        var parameters = Parse(plate);

        Assert.NotEmpty(parameters.Filter.PlateSearchTokens);

        var page = await database.Query.SearchAsync(parameters, CancellationToken.None);

        Assert.Equal(new[] { 1, 3 }, page.Items.Select(item => item.Id).OrderBy(id => id).ToArray());
    }

    [Theory]
    [InlineData("۶۸ ایران ۱۱۴ ع ۹۹")]
    [InlineData("۱۲ ایران ۳۴۵ ب ۶۷")]
    [InlineData("۶۸ ۹۹")]
    public async Task SearchAsync_RejectsPlatesThatDoNotMatchEveryToken(string plate)
    {
        using var database = new SqliteTestDatabase();
        var parameters = Parse(plate);

        var page = await database.Query.SearchAsync(parameters, CancellationToken.None);

        if (plate == "۱۲ ایران ۳۴۵ ب ۶۷")
        {
            Assert.Equal(new[] { 2 }, page.Items.Select(item => item.Id).ToArray());
        }
        else
        {
            Assert.Empty(page.Items);
        }
    }

    [Fact]
    public async Task SearchAsync_PreservesRawPlateAndExistingDisplayFormatting()
    {
        using var database = new SqliteTestDatabase();
        var page = await database.Query.SearchAsync(Parse("68 ایران 114 ع 98"), CancellationToken.None);
        var row = Assert.Single(page.Items, item => item.Id == 1);

        Assert.Equal(StoredPlate, row.PlateNumber);
        Assert.Equal(StoredPlate, row.PlateDisplay);
    }

    [Fact]
    public async Task SearchAsync_EmptyPlateReturnsAllRows()
    {
        using var database = new SqliteTestDatabase();
        var page = await database.Query.SearchAsync(Parse(null), CancellationToken.None);

        Assert.Equal(3, page.TotalCount);
    }

    [Fact]
    public void BuildPlatePredicate_TranslatesAllTokensToSqlServer()
    {
        var parameters = Parse("۱۱۴ ع ۹۸ ۶۸ ایران");
        var method = typeof(VehicleReportQuery).GetMethod(
            "BuildPlatePredicate",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        var predicate = (Expression<Func<VehicleRecord, bool>>)method!.Invoke(null, new object[] { parameters.Filter })!;
        var options = new DbContextOptionsBuilder<MonitoringDbContext>()
            .UseSqlServer("Server=.;Database=VehicleWeightQueryTranslationOnly;Trusted_Connection=True;TrustServerCertificate=True;")
            .Options;

        using var context = new MonitoringDbContext(options);
        var sql = context.Vehicles.Where(predicate).ToQueryString();

        Assert.Contains("REPLACE(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(5, CountOccurrences(sql, "LIKE", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RequestParser_StoresNormalizedIndependentTokens()
    {
        var parameters = Parse("۱۱۴ ع ۹۸ ۶۸ ایران");

        Assert.Equal(new[] { "114", "ع", "98", "68", "ایران" }, parameters.Filter.PlateSearchTokens);
        Assert.Equal("۱۱۴ ع ۹۸ ۶۸ ایران", parameters.Filter.PlateRaw);
        Assert.True(parameters.Filter.HasPlate);
    }

    [Theory]
    [InlineData("۶۸", null, null, null)]
    [InlineData("6", null, null, null)]
    [InlineData("8", null, null, null)]
    [InlineData("٦٨", null, null, null)]
    [InlineData(null, "ع", null, null)]
    [InlineData(null, null, "۱۱۴", null)]
    [InlineData(null, null, "11", null)]
    [InlineData(null, null, "1", null)]
    [InlineData(null, null, "١-١٤", null)]
    [InlineData(null, null, null, "۹۸")]
    [InlineData(null, null, null, "9")]
    [InlineData(null, null, null, "٩/٨")]
    [InlineData("۶۸", "ع", "۱۱۴", "۹۸")]
    [InlineData("۶۸", null, "۱۱۴", null)]
    [InlineData(null, "ع", null, "۹۸")]
    public async Task SearchAsync_FiltersByIndependentPlateSections(
        string? part1,
        string? letter,
        string? part2,
        string? part3)
    {
        using var database = new SqliteTestDatabase();
        var parameters = ParseSections(part1, letter, part2, part3);

        Assert.True(parameters.Filter.HasPlateSections);
        Assert.True(parameters.Filter.HasPlate);

        var page = await database.Query.SearchAsync(parameters, CancellationToken.None);

        Assert.Equal(new[] { 1, 3 }, page.Items.Select(item => item.Id).OrderBy(id => id).ToArray());
    }

    [Theory]
    [InlineData("۱۱۴", null, null, null)]
    [InlineData("۱۹۸", null, null, null)]
    [InlineData(null, null, "۶۸", null)]
    [InlineData(null, null, null, "۱۱۴")]
    [InlineData("۶۸", null, "۳۴۵", null)]
    [InlineData("۱۲", null, "۱۱۴", null)]
    [InlineData("۶۸", "ب", null, null)]
    [InlineData("۶۸", "ع", "۱۱۴", "۶۷")]
    [InlineData("۶۸", null, null, "۹۹")]
    public async Task SearchAsync_RejectsSectionMismatchesAndCrossSectionValues(
        string? part1,
        string? letter,
        string? part2,
        string? part3)
    {
        using var database = new SqliteTestDatabase();
        var page = await database.Query.SearchAsync(
            ParseSections(part1, letter, part2, part3),
            CancellationToken.None);

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task SearchAsync_CombinesPopulatedSectionsWithAnd()
    {
        using var database = new SqliteTestDatabase();

        var matched = await database.Query.SearchAsync(
            ParseSections("۱۲", "ب", "۳۴۵", "۶۷"),
            CancellationToken.None);
        Assert.Equal(new[] { 2 }, matched.Items.Select(item => item.Id).ToArray());

        var mismatched = await database.Query.SearchAsync(
            ParseSections("۱۲", "ب", "۱۱۴", "۶۷"),
            CancellationToken.None);
        Assert.Empty(mismatched.Items);
    }

    [Theory]
    [InlineData("ی")]
    [InlineData("ي")]
    public async Task SearchAsync_NormalizesArabicLetterVariantInLetterSection(string letter)
    {
        using var database = new SqliteTestDatabase("۶۸ ایران ۱۱۴ ي ۹۸");
        var page = await database.Query.SearchAsync(
            ParseSections(null, letter, null, null),
            CancellationToken.None);

        Assert.Equal(new[] { 4 }, page.Items.Select(item => item.Id).ToArray());
    }

    [Fact]
    public async Task SearchAsync_SectionFilterPreservesRawPlateAndDisplay()
    {
        using var database = new SqliteTestDatabase();
        var page = await database.Query.SearchAsync(
            ParseSections("۶۸", "ع", "۱۱۴", "۹۸"),
            CancellationToken.None);
        var row = Assert.Single(page.Items, item => item.Id == 1);

        Assert.Equal(StoredPlate, row.PlateNumber);
        Assert.Equal(StoredPlate, row.PlateDisplay);
    }

    [Fact]
    public void RequestParser_NormalizesFourPlateSectionsAndIgnoresWhitespace()
    {
        var parser = new VehicleReportRequestParser(Options.Create(new ReportingOptions()));
        Assert.True(
            parser.TryParse(
                new VehicleReportQueryRequest
                {
                    Part1 = " ۶۸ ",
                    Letter = " ي ",
                    Part2 = "١-١٤",
                    Part3 = " ۹/۸ "
                },
                out var parameters,
                out var error),
            error);

        Assert.Equal("68", parameters.Filter.Part1);
        Assert.Equal("ی", parameters.Filter.Letter);
        Assert.Equal("114", parameters.Filter.Part2);
        Assert.Equal("98", parameters.Filter.Part3);
        Assert.True(parameters.Filter.HasPlateSections);
        Assert.True(parameters.Filter.HasPlate);
        Assert.Empty(parameters.Filter.PlateSearchTokens);
        Assert.Null(parameters.Filter.PlateRaw);

        Assert.True(
            parser.TryParse(
                new VehicleReportQueryRequest
                {
                    Part1 = " ",
                    Letter = "\t",
                    Part2 = "-",
                    Part3 = null
                },
                out var empty,
                out error),
            error);
        Assert.False(empty.Filter.HasPlateSections);
        Assert.False(empty.Filter.HasPlate);
    }

    [Fact]
    public void BuildPlatePredicate_TranslatesSectionFiltersToSqlServer()
    {
        var parameters = ParseSections("۶۸", "ع", "۱۱۴", "۹۸");
        var method = typeof(VehicleReportQuery).GetMethod(
            "BuildPlatePredicate",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        var predicate = (Expression<Func<VehicleRecord, bool>>)method!.Invoke(null, new object[] { parameters.Filter })!;
        var options = new DbContextOptionsBuilder<MonitoringDbContext>()
            .UseSqlServer("Server=.;Database=VehicleWeightQueryTranslationOnly;Trusted_Connection=True;TrustServerCertificate=True;")
            .Options;

        using var context = new MonitoringDbContext(options);
        var sql = context.Vehicles.Where(predicate).ToQueryString();

        Assert.Contains("REPLACE(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SUBSTRING(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(4, CountOccurrences(sql, "LIKE", StringComparison.OrdinalIgnoreCase));
    }

    private static VehicleReportQueryParameters Parse(string? plate)
    {
        var parser = new VehicleReportRequestParser(Options.Create(new ReportingOptions()));
        Assert.True(
            parser.TryParse(new VehicleReportQueryRequest { Plate = plate }, out var parameters, out var error),
            error);
        return parameters;
    }

    private static VehicleReportQueryParameters ParseSections(
        string? part1,
        string? letter,
        string? part2,
        string? part3)
    {
        var parser = new VehicleReportRequestParser(Options.Create(new ReportingOptions()));
        Assert.True(
            parser.TryParse(
                new VehicleReportQueryRequest
                {
                    Part1 = part1,
                    Letter = letter,
                    Part2 = part2,
                    Part3 = part3
                },
                out var parameters,
                out var error),
            error);
        return parameters;
    }

    private static int CountOccurrences(string text, string value, StringComparison comparison)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, comparison)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private sealed class SqliteTestDatabase : IDbContextFactory<MonitoringDbContext>, IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<MonitoringDbContext> _options;

        public SqliteTestDatabase(params string[] extraPlates)
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _options = new DbContextOptionsBuilder<MonitoringDbContext>()
                .UseSqlite(_connection)
                .Options;

            using var context = CreateDbContext();
            context.Database.EnsureCreated();
            context.Vehicles.AddRange(
                CreateVehicle(1, StoredPlate),
                CreateVehicle(2, OtherPlate),
                CreateVehicle(3, ArabicStoredPlate));
            for (var i = 0; i < extraPlates.Length; i++)
            {
                context.Vehicles.Add(CreateVehicle(4 + i, extraPlates[i]));
            }
            context.SaveChanges();

            Query = new VehicleReportQuery(
                this,
                Options.Create(new ViolationCodeOptions()),
                Options.Create(new ReportingOptions()));
        }

        public VehicleReportQuery Query { get; }

        public MonitoringDbContext CreateDbContext() => new(_options);

        public Task<MonitoringDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());

        public void Dispose()
        {
            _connection.Dispose();
        }

        private static VehicleRecord CreateVehicle(int id, string plate) => new()
        {
            Id = id,
            Timestamp = new DateTime(2026, 1, 1, 10, 0, 0),
            PlateNumber = plate,
            TotalWeight = 1000,
            MaxAllowedWeightForClass = 1000,
            MaxAllowedSpeedForClass = 100,
            TotalOverWeight = 0
        };
    }
}
