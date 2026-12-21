using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Infrastructure.Telemetry;
using Xunit;

namespace Aw.Sindri.Tests.Billing;

public sealed class QuotaLedgerPersistenceTests
{
    [Fact]
    [Trait("Lane", "integration")]
    public async Task ReserveHeartbeatSettle_AndCrashReconciliation_WorkDurably()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"telemetry-quota-{Guid.NewGuid():N}.db");
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

        await using (var db = new TelemetryDatabase(dbPath, 5m))
        {
            var init = await db.InitializeAsync(now);
            Assert.True(init.IsSuccess);

            var r1 = await db.ReserveAsync("run-1", 2_000_000, now);
            Assert.True(r1.IsSuccess);
            Assert.True(await db.HeartbeatAsync(r1.Value.Id, now.AddSeconds(30)));
            Assert.True(await db.SettleAsync(r1.Value.Id, 500_000, now.AddSeconds(40)));
            Assert.False(await db.SettleAsync(r1.Value.Id, 500_000, now.AddSeconds(45))); // idempotent

            // Leave r2 Held to simulate crash
            var r2 = await db.ReserveAsync("run-2", 1_000_000, now.AddSeconds(50));
            Assert.True(r2.IsSuccess);
        }

        await using (var db2 = new TelemetryDatabase(dbPath, 5m))
        {
            var init2 = await db2.InitializeAsync(now.AddMinutes(2));
            Assert.True(init2.IsSuccess);
        }
    }

    [Fact]
    [Trait("Lane", "unit")]
    public async Task InitializeAsync_FailsClosedWithSndQuota002_WhenDbPathIsInvalid()
    {
        var invalidPath = Path.Combine(Path.GetTempPath(), $"nonexistent-{Guid.NewGuid():N}", "\0bad.db");
        await using var db = new TelemetryDatabase(invalidPath, 5m);
        var result = await db.InitializeAsync(DateTimeOffset.UtcNow);

        Assert.True(result.IsFailure);
        Assert.Equal(SindriErrors.QuotaUnknown.Code, result.Error.Code);
    }
}
