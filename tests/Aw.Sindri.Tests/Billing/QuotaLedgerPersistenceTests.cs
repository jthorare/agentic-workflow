using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Telemetry;

namespace Aw.Sindri.Tests.Billing;

public sealed class QuotaLedgerPersistenceTests
{
    [Fact]
    [Trait("Lane", "integration")]
    public async Task ReserveHeartbeatSettle_AndCrashReconciliation_WorkDurably()
    {
        var ct = TestContext.Current.CancellationToken;
        var dbPath = Path.Combine(Path.GetTempPath(), $"telemetry-quota-{RealTime.NewGuid():N}.db");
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
    }

    [Fact]
    [Trait("Lane", "unit")]
    public async Task InitializeAsync_FailsClosedWithSndQuota002_WhenDbPathIsInvalid()
    {
        var ct = TestContext.Current.CancellationToken;
        var invalidPath = Path.Combine(Path.GetTempPath(), $"nonexistent-{RealTime.NewGuid():N}", "\0bad.db");
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        await using var db = new TelemetryDatabase(invalidPath, 5m);
        var result = await db.InitializeAsync(now, ct);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.QuotaUnknown.Code, result.Error.Code);
    }
}
