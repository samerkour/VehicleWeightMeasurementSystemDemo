using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RmtoSync.Configuration;
using RmtoSync.Data;
using Xunit;
using Xunit.Abstractions;

namespace RmtoSync.Tests;

/// <summary>
/// Regression tests for the "stuck on one image" defect:
/// a record that always fails must not stay in the pending window forever and block newer records.
/// These run against the configured dev database and clean up after themselves.
/// </summary>
public class SendQueueRetryTests(ITestOutputHelper output)
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan NoBackoff = TimeSpan.Zero;

    [Fact]
    public async Task PoisonRecord_IsAbandonedAfterMaxAttempts_AndStopsBlockingQueue()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;

            // هر دو رکورد ابتدا در صف انتخاب می‌شوند.
            var first = await queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);
            Assert.Contains(first, p => p.PhotoId == ctx.PoisonPhotoId);
            Assert.Contains(first, p => p.PhotoId == ctx.HealthyPhotoId);

            // رکوردِ خراب تا سقف تلاش مجاز، هر بار ادعا و ناموفق می‌شود.
            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                var claimed = await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default);
                Assert.Equal(attempt, claimed);

                await queue.RecordTerminalErrorAsync(ctx.PoisonPhotoId, $"simulated failure #{attempt}", default);

                var isLastAttempt = claimed >= MaxAttempts;
                if (isLastAttempt)
                {
                    Assert.True(await queue.AbandonAfterMaxRetriesAsync(
                        ctx.PoisonPhotoId, "abandoned after 3 attempts", default));
                }
            }

            // سقف تلاش: دیگر قابل ادعا نیست، حتی اگر کسی مستقیم درخواست کند.
            Assert.Equal(0, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));

            // رکوردِ رهاشده از صف خارج شده ولی رکورد سالم هنوز در صف است ⇒ صف جلو نمی‌افتد.
            var after = await queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);
            Assert.DoesNotContain(after, p => p.PhotoId == ctx.PoisonPhotoId);
            Assert.Contains(after, p => p.PhotoId == ctx.HealthyPhotoId);

            var row = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
            Assert.True(row.Abandoned, "TerminalAbandoned must be set");
            Assert.False(row.Sent, "an abandoned/failed record must never be marked successfully sent");
            Assert.Equal(MaxAttempts, row.Attempts);
            Assert.Equal("abandoned after 3 attempts", row.LastError);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task TransientFailure_PreservesRetryBudget_AndKeepsRecordPending()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;
            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));

            // A timeout/network failure must not consume the retry budget or abandon the record.
            Assert.True(await queue.RecordRetryableFailureAsync(
                ctx.PoisonPhotoId, "[SendImage] transient network failure", default));

            var row = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
            Assert.False(row.Abandoned);
            Assert.False(row.Sent);
            Assert.Equal(0, row.Attempts);
            Assert.NotNull(row.LastAttemptAt);
            Assert.Contains("transient", row.LastError, StringComparison.OrdinalIgnoreCase);

            // Still pending after the backoff window even with a single allowed attempt.
            var pending = await queue.GetPendingTtoBatchAsync(50, 1, NoBackoff, default, ctx.LineId);
            Assert.Contains(pending, p => p.PhotoId == ctx.PoisonPhotoId);

            // Backoff still defers an immediate retry.
            var deferred = await queue.GetPendingTtoBatchAsync(
                50, MaxAttempts, TimeSpan.FromHours(1), default, ctx.LineId);
            Assert.DoesNotContain(deferred, p => p.PhotoId == ctx.PoisonPhotoId);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task TransientFailures_ExceedingMaxAttempts_StillAllowRecovery()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;

            // More transient failures than MaxAttempts must never burn the budget or abandon.
            for (var i = 0; i < MaxAttempts + 2; i++)
            {
                Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
                Assert.True(await queue.RecordRetryableFailureAsync(
                    ctx.PoisonPhotoId, $"[SendImage] transport failure #{i}", default));

                var afterFailure = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
                Assert.False(afterFailure.Abandoned);
                Assert.False(afterFailure.Sent);
                Assert.Equal(0, afterFailure.Attempts);
            }

            var pending = await queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);
            Assert.Contains(pending, p => p.PhotoId == ctx.PoisonPhotoId);

            // Once the network recovers, the same record can be claimed and marked sent.
            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            Assert.True(await queue.TryMarkTerminalSentAsync(ctx.PoisonPhotoId, DateTime.Now, default));

            var recovered = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
            Assert.True(recovered.Sent);
            Assert.False(recovered.Abandoned);

            // Duplicate prevention: a sent record can never be claimed or marked sent twice.
            Assert.Equal(0, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            Assert.False(await queue.TryMarkTerminalSentAsync(ctx.PoisonPhotoId, DateTime.Now.AddMinutes(1), default));
            var afterSent = await queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);
            Assert.DoesNotContain(afterSent, p => p.PhotoId == ctx.PoisonPhotoId);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task PermanentFailure_AbandonsOnlyThatRecord_AndHealthyRecordContinues()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;
            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            Assert.True(await queue.AbandonAfterMaxRetriesAsync(
                ctx.PoisonPhotoId, "[SendImage] رد قطعی — شناسه ارجاع نامعتبر (1013)", default));

            var failed = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
            Assert.True(failed.Abandoned);
            Assert.False(failed.Sent);
            Assert.Equal(1, failed.Attempts);

            // The healthy sibling is still claimable and can be sent normally.
            var pending = await queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);
            Assert.DoesNotContain(pending, p => p.PhotoId == ctx.PoisonPhotoId);
            Assert.Contains(pending, p => p.PhotoId == ctx.HealthyPhotoId);

            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.HealthyPhotoId, MaxAttempts, default));
            Assert.True(await queue.TryMarkTerminalSentAsync(ctx.HealthyPhotoId, DateTime.Now, default));

            var healthy = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.HealthyPhotoId);
            Assert.True(healthy.Sent);
            Assert.False(healthy.Abandoned);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task AbandonedRecord_IsNotMarkedSent_AndCannotBeClaimedAgain()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;
            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            Assert.True(await queue.AbandonAfterMaxRetriesAsync(
                ctx.PoisonPhotoId, "[SendImage] permanent rejection", default));

            var row = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
            Assert.True(row.Abandoned);
            Assert.False(row.Sent, "TerminalSent requires confirmed RMTO success");
            Assert.Equal("[SendImage] permanent rejection", row.LastError);

            Assert.Equal(0, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            Assert.False(await queue.TryMarkTerminalSentAsync(ctx.PoisonPhotoId, DateTime.Now, default));
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task FailedRecord_IsNotRetriedImmediately_WhenBackoffIsConfigured()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;
            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            await queue.RecordTerminalErrorAsync(ctx.PoisonPhotoId, "boom", default);

            // با backoff یک‌ساعته، رکوردی که همین حالا شکست خورده نباید در همین چرخه دوباره انتخاب شود.
            var withBackoff = await queue.GetPendingTtoBatchAsync(
                50, MaxAttempts, TimeSpan.FromHours(1), default, ctx.LineId);
            Assert.DoesNotContain(withBackoff, p => p.PhotoId == ctx.PoisonPhotoId);
            Assert.Contains(withBackoff, p => p.PhotoId == ctx.HealthyPhotoId);

            // بدون backoff، دوباره در دسترس است (تلاش مجدد).
            var withoutBackoff = await queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);
            Assert.Contains(withoutBackoff, p => p.PhotoId == ctx.PoisonPhotoId);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task TtoSuccess_ResetsAttempts_SoImagePhaseGetsFreshBudget()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            var queue = ctx.Queue;
            Assert.Equal(1, await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default));
            await queue.TryBeginAttemptAsync(ctx.PoisonPhotoId, MaxAttempts, default);

            await queue.MarkTtoRegisteredAsync(
                ctx.PoisonPhotoId, passInfoId: 555, packId: 66, ctx.Timestamp, default);

            var row = await TestData.ReadStateAsync(ctx.ConnectionString, ctx.PoisonPhotoId);
            Assert.Equal(0, row.Attempts);
            Assert.Null(row.LastAttemptAt);
            Assert.True(row.TtoRegistered);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    [Fact]
    public async Task AnprRecord_WithoutWeightSpeedOrConfidence_IsStillEligible()
    {
        var ctx = await TestData.CreateAsync(output);
        if (ctx is null)
            return;

        try
        {
            await ctx.ClearSensorDataAsync();

            // ایستگاه فقط-دوربین: نه وزن، نه سرعت، نه confidence. پیش‌تر هر سه شرط
            // باعث می‌شد رکوردِ دارای پلاک کامل بی‌صدا از صف حذف شود.
            var pending = await ctx.Queue.GetPendingTtoBatchAsync(50, MaxAttempts, NoBackoff, default, ctx.LineId);

            Assert.Contains(pending, p => p.PhotoId == ctx.HealthyPhotoId);
        }
        finally
        {
            await ctx.DisposeAsync();
        }
    }

    private sealed class TestData : IAsyncDisposable
    {
        private readonly string _lineCode;
        private readonly int _lineId;
        private readonly int _vehicleId;

        private TestData(
            string connectionString,
            CameraPhotoQueueRepository queue,
            long poisonPhotoId,
            long healthyPhotoId,
            string lineCode,
            int lineId,
            int vehicleId,
            DateTime timestamp)
        {
            ConnectionString = connectionString;
            Queue = queue;
            PoisonPhotoId = poisonPhotoId;
            HealthyPhotoId = healthyPhotoId;
            _lineCode = lineCode;
            _lineId = lineId;
            _vehicleId = vehicleId;
            Timestamp = timestamp;
        }

        public string ConnectionString { get; }
        public CameraPhotoQueueRepository Queue { get; }
        public long PoisonPhotoId { get; }
        public long HealthyPhotoId { get; }
        public int LineId => _lineId;
        public DateTime Timestamp { get; }

        public static async Task<TestData?> CreateAsync(ITestOutputHelper output)
        {
            var repoRoot = new DirectoryInfo(AppContext.BaseDirectory);
            while (repoRoot is not null && !File.Exists(Path.Combine(repoRoot.FullName, "RmtoSync", "appsettings.json")))
                repoRoot = repoRoot.Parent;

            var config = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(repoRoot!.FullName, "RmtoSync", "appsettings.json"), optional: false)
                .Build();

            var cs = config.GetConnectionString("DefaultConnection")!;
            try
            {
                await using var probe = new SqlConnection(cs);
                await probe.OpenAsync();
            }
            catch (Exception ex)
            {
                output.WriteLine($"SKIPPED — dev database unavailable: {ex.Message}");
                return null;
            }

            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
            services.AddSingleton<IConfiguration>(config);
            services.AddDbContextFactory<RmtoSyncDbContext>(o => o.UseSqlServer(cs));
            services.AddSingleton<CameraPhotoQueueRepository>();
            var provider = services.BuildServiceProvider();

            var lineCode = "ZTEST" + Guid.NewGuid().ToString("N")[..6];
            var marker = "ZZSENDTEST" + Guid.NewGuid().ToString("N")[..6];
            var now = DateTime.Now;

            await using (var conn = new SqlConnection(cs))
            {
                await conn.OpenAsync();

                int lineId;
                int vehicleId;

                await using (var seed = new SqlCommand(
                    """
                    INSERT INTO Lines (LineCode, LineName) VALUES (@lineCode, N'RmtoSync send-queue test');
                    DECLARE @lineId int = SCOPE_IDENTITY();
                    INSERT INTO Vehicles (LineId, Timestamp) VALUES (@lineId, @ts);
                    SELECT @lineId AS LineId, CAST(SCOPE_IDENTITY() AS int) AS VehicleId;
                    """, conn))
                {
                    seed.Parameters.AddWithValue("@lineCode", lineCode);
                    seed.Parameters.AddWithValue("@ts", now);
                    await using var seedReader = await seed.ExecuteReaderAsync();
                    await seedReader.ReadAsync();
                    lineId = seedReader.GetInt32(0);
                    vehicleId = seedReader.GetInt32(1);
                }

                async Task<long> InsertPhotoAsync(string name)
                {
                    await using var cmd = new SqlCommand(
                        """
                        INSERT INTO CameraPhotos (VehicleId, FileName, FullPath, CapturedAt, ImportedAt, PlateP1, PlateP2, PlateP3, PlateP4, TerminalSent, TerminalTtoRegistered, TerminalImageExpired)
                        OUTPUT INSERTED.Id
                        VALUES (@vehicleId, @marker + '_' + @name + '.jpg', @fullPath, @ts, @ts, N'11', N'ب', N'123', N'12', 0, 0, 0);
                        """, conn);
                    cmd.Parameters.AddWithValue("@vehicleId", vehicleId);
                    cmd.Parameters.AddWithValue("@marker", marker);
                    cmd.Parameters.AddWithValue("@name", name);
                    cmd.Parameters.AddWithValue("@fullPath", $@"C:\nonexistent\{name}.jpg");
                    cmd.Parameters.AddWithValue("@ts", now);

                    var id = Convert.ToInt64(await cmd.ExecuteScalarAsync());
                    return id;
                }

                var poisonPhotoId = await InsertPhotoAsync("poison");
                var healthyPhotoId = await InsertPhotoAsync("healthy");

                // مقادیر لازم برای عبور از فیلتر صف (وزن/سرعت/اطمینان پلاک و وضعیت پایه)
                await using (var setup = new SqlCommand(
                    $"""
                    UPDATE v SET PlateReadStatus = 1, PlateConfidence = 0.95, Speed = 50, AverageSpeed = 48,
                                  TotalWeight = 12000, VehicleClass = 1
                    FROM Vehicles v WHERE v.Id = @vehicleId;
                    """, conn))
                {
                    setup.Parameters.AddWithValue("@vehicleId", vehicleId);
                    await setup.ExecuteNonQueryAsync();
                }

                return new TestData(
                    cs,
                    provider.GetRequiredService<CameraPhotoQueueRepository>(),
                    poisonPhotoId,
                    healthyPhotoId,
                    lineCode,
                    lineId,
                    vehicleId,
                    now);
            }
        }

        public async Task ClearSensorDataAsync()
        {
            // A camera-only station has no WIM weight, no radar speed and often no OCR score.
            // Those columns must not decide eligibility (they did before, dropping ~4,000 records).
            await using var conn = new SqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(
                """
                UPDATE v SET TotalWeight = 0, Speed = 0, AverageSpeed = 0, PlateConfidence = 0, PlateReadStatus = 0
                FROM Vehicles v WHERE v.Id = @vehicleId;
                """, conn);
            cmd.Parameters.AddWithValue("@vehicleId", _vehicleId);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<(bool Abandoned, bool Sent, bool TtoRegistered, int Attempts, DateTime? LastAttemptAt, string? LastError)>
            ReadStateAsync(string connectionString, long photoId)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(
                """
                SELECT ISNULL(TerminalAbandoned, 0), ISNULL(TerminalSent, 0), ISNULL(TerminalTtoRegistered, 0),
                       ISNULL(TerminalSendAttempts, 0), TerminalLastAttemptAt, TerminalLastError
                FROM CameraPhotos WHERE Id = @id;
                """, conn);
            cmd.Parameters.AddWithValue("@id", photoId);

            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync(), "test record disappeared");
            return (
                r.GetBoolean(0),
                r.GetBoolean(1),
                r.GetBoolean(2),
                r.GetInt32(3),
                r.IsDBNull(4) ? null : r.GetDateTime(4),
                r.IsDBNull(5) ? null : r.GetString(5));
        }

        public async ValueTask DisposeAsync()
        {
            await using var conn = new SqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(
                $"""
                DELETE FROM CameraPhotos WHERE VehicleId = @vehicleId;
                DELETE FROM Vehicles WHERE Id = @vehicleId;
                DELETE FROM Lines WHERE Id = @lineId;
                """, conn);
            cmd.Parameters.AddWithValue("@vehicleId", _vehicleId);
            cmd.Parameters.AddWithValue("@lineId", _lineId);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
