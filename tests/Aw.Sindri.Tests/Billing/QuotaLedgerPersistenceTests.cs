using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Telemetry;
using Aw.Sindri.Tests.Sandbox.Egress;

namespace Aw.Sindri.Tests.Billing;

public sealed class QuotaLedgerPersistenceTests
{
    [Fact]
    [Trait("Lane", "integration")]
    public async Task ReserveHeartbeatSettle_AndCrashReconciliation_WorkDurably()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        var dbPath = Path.Combine(temp.Path, "telemetry-quota.db");
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

        await using (var db = new TelemetryDatabase(dbPath, 5m))
        {
            var init = await db.InitializeAsync(now, ct);
            Assert.True(init.IsSuccess);

            var r1 = await db.ReserveAsync("run-1", 2_000_000, now, ct);
            Assert.True(r1.IsSuccess);
            Assert.True(await db.HeartbeatAsync(r1.Value.Id, now.AddSeconds(30), ct));
            var call = new ProxyCallRecord("req-1", "run-1", "openai", "gpt-5", 1, 1, 0, 0, 500_000, r1.Value.Id.Value, ErrorSummary: null, now.AddSeconds(40));
            Assert.True(await db.SettleCallAsync(r1.Value.Id, call, ct));
            Assert.False(await db.SettleCallAsync(r1.Value.Id, call, ct)); // idempotent

            // Leave r2 Held to simulate crash
            var r2 = await db.ReserveAsync("run-2", 1_000_000, now.AddSeconds(50), ct);
            Assert.True(r2.IsSuccess);
        }

        await using var db2 = new TelemetryDatabase(dbPath, 5m);
        var init2 = await db2.InitializeAsync(now.AddMinutes(2), ct);
        Assert.True(init2.IsSuccess);
        var exceedsRemaining = await db2.ReserveAsync("run-3", 3_500_001, now.AddMinutes(2), ct);
        Assert.True(exceedsRemaining.IsError);
        Assert.True((await db2.ReserveAsync("run-4", 3_500_000, now.AddMinutes(2), ct)).IsSuccess);
    }

    [Fact]
    [Trait("Lane", "integration")]
    public async Task InitializeAsync_PreservesExistingParentDirectoryMode_AndRestrictsNewDirectoryAndDb()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        using var temp = new TempDirectory();
        const UnixFileMode existingDirMode =
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temp.Path, existingDirMode);
        }

        var existingDbPath = Path.Combine(temp.Path, "telemetry.db");
        await using (var db = new TelemetryDatabase(existingDbPath, 5m))
        {
            Assert.True((await db.InitializeAsync(now, ct)).IsSuccess);
        }

        var freshDir = Path.Combine(temp.Path, "fresh");
        var freshDbPath = Path.Combine(freshDir, "telemetry.db");
        await using (var freshDb = new TelemetryDatabase(freshDbPath, 5m))
        {
            Assert.True((await freshDb.InitializeAsync(now, ct)).IsSuccess);
        }

        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode ownerRw = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            const UnixFileMode ownerRwx = ownerRw | UnixFileMode.UserExecute;
            Assert.Equal(existingDirMode, File.GetUnixFileMode(temp.Path));
            Assert.Equal(ownerRw, File.GetUnixFileMode(existingDbPath));
            Assert.Equal(ownerRwx, File.GetUnixFileMode(freshDir));
            Assert.Equal(ownerRw, File.GetUnixFileMode(freshDbPath));
        }
    }

    [Fact]
    [Trait("Lane", "integration")]
    public async Task InitializeAsync_SucceedsDirectlyInSystemTempDirectory()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var dbPath = Path.Combine(Path.GetTempPath(), $"telemetry-existing-{RealTime.NewGuid():N}.db");
        try
        {
            await using var db = new TelemetryDatabase(dbPath, 5m);
            Assert.True((await db.InitializeAsync(now, ct)).IsSuccess);
        }
        finally
        {
            DeleteSqliteFiles(dbPath);
        }
    }

    [Fact]
    [Trait("Lane", "unit")]
    public async Task InitializeAsync_FailsClosedWithSndQuota002_WhenDbPathIsInvalid()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        var invalidPath = Path.Combine(temp.Path, "nonexistent", "\0bad.db");
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        await using var db = new TelemetryDatabase(invalidPath, 5m);
        var result = await db.InitializeAsync(now, ct);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.QuotaUnknown.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_new_utc_day_starts_with_the_whole_cap()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        var lateEvening = new DateTimeOffset(2026, 12, 20, 23, 59, 0, TimeSpan.Zero);
        await using var db = new TelemetryDatabase(Path.Combine(temp.Path, TelemetryDatabase.FileName), 5m);
        Assert.True((await db.InitializeAsync(lateEvening, ct)).IsSuccess);
        Assert.True((await db.ReserveAsync("run-1", 5_000_000, lateEvening, ct)).IsSuccess);

        var sameDay = await db.ReserveAsync("run-2", 1, lateEvening.AddSeconds(59), ct);
        var nextDay = await db.ReserveAsync("run-3", 5_000_000, lateEvening.AddMinutes(1), ct);

        Assert.Equal(SindriErrors.QuotaCapReached.Code, sameDay.Error.Code);
        Assert.True(nextDay.IsSuccess);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Calls_older_than_30_days_go_with_the_first_reservation_of_a_day_and_a_repeated_request_is_one_row()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var path = Path.Combine(temp.Path, TelemetryDatabase.FileName);
        await using var db = new TelemetryDatabase(path, 5m);
        Assert.True((await db.InitializeAsync(start, ct)).IsSuccess);
        await Settle(db, "req-old", start, ct);
        await Settle(db, "req-kept", start.AddDays(2), ct);
        await Settle(db, "req-kept", start.AddDays(2), ct);
        Assert.Equal(["req-kept", "req-old"], await RequestIds(path, ct));

        Assert.True((await db.ReserveAsync("run", 1, start.AddDays(31), ct)).IsSuccess);

        Assert.Equal(["req-kept"], await RequestIds(path, ct));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Reservations_approvals_and_asks_of_a_past_month_go_with_their_calls()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        var start = new DateTimeOffset(2026, 11, 1, 23, 59, 59, TimeSpan.Zero);
        var path = Path.Combine(temp.Path, TelemetryDatabase.FileName);
        var launch = LaunchId.From("LCH-000000000000000000000000000000aa");
        await using var db = new TelemetryDatabase(path, 0.00001m);
        Assert.True((await db.InitializeAsync(start, ct)).IsSuccess);
        await Settle(db, "req-old", start, ct);   // spends the cap
        _ = await db.RefusedAsync(launch, 5, start, ct);
        _ = await db.DecideAsync(new(launch, ExtraUsageAction.Approve), start, ct);
        Assert.True((await db.ReserveAsync(launch.Value, 5, start, ct)).IsSuccess);
        _ = await db.RefusedAsync(launch, 5, start, ct);
        await Settle(db, "req-kept", start.AddDays(2), ct);
        Assert.Equal((3L, 1L, 1L), await Counts(path, ct));

        Assert.True((await db.ReserveAsync("run", 1, start.AddDays(32), ct)).IsSuccess);

        Assert.Equal((2L, 0L, 0L), await Counts(path, ct));   // req-kept's and the new one
        Assert.Equal(["req-kept"], await RequestIds(path, ct));
    }

    private static async Task<(long Reservations, long Grants, long Asks)> Counts(string path, CancellationToken ct)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=false");
        await connection.OpenAsync(ct);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT (SELECT COUNT(*) FROM quota_reservations), (SELECT COUNT(*) FROM quota_grants), (SELECT COUNT(*) FROM quota_asks)";
        await using var row = await query.ExecuteReaderAsync(ct);
        Assert.True(await row.ReadAsync(ct));
        return (row.GetInt64(0), row.GetInt64(1), row.GetInt64(2));
    }

    private static async Task Settle(TelemetryDatabase db, string request, DateTimeOffset at, CancellationToken ct)
    {
        var held = await db.ReserveAsync("run", 10, at, ct);
        var call = new ProxyCallRecord(request, "LCH-1", "openai", "gpt-5", 1, 1, 0, 0, 10, held.Value.Id.Value, ErrorSummary: null, at);
        Assert.True(await db.SettleCallAsync(held.Value.Id, call, ct));
    }

    private static async Task<IReadOnlyList<string>> RequestIds(string path, CancellationToken ct)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=false");
        await connection.OpenAsync(ct);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT request_id FROM proxy_calls ORDER BY request_id";
        await using var rows = await query.ExecuteReaderAsync(ct);
        var ids = new List<string>();
        while (await rows.ReadAsync(ct))
        {
            ids.Add(rows.GetString(0));
        }

        return ids;
    }

    private static void DeleteSqliteFiles(string dbPath)
    {
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var path = dbPath + suffix;
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
