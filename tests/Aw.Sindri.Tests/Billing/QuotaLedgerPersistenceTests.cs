using Aw.Kernel.Testing;
using Aw.Sindri.Core;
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
            Assert.True(await db.SettleAsync(r1.Value.Id, 500_000, now.AddSeconds(40), ct));
            Assert.False(await db.SettleAsync(r1.Value.Id, 500_000, now.AddSeconds(45), ct)); // idempotent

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
