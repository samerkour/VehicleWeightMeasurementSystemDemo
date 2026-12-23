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

    private static VehicleReportQueryParameters Parse(string? plate)
    {
        var parser = new VehicleReportRequestParser(Options.Create(new ReportingOptions()));
        Assert.True(
            parser.TryParse(new VehicleReportQueryRequest { Plate = plate }, out var parameters, out var error),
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

        public SqliteTestDatabase()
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
