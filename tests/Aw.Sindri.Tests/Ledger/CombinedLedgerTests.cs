using Aw.Kernel.Data;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Ledger;

[Lane(TestLane.Integration)]
public sealed class CombinedLedgerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Replies_and_stage_sessions_coexist_and_replay_keeps_the_applied_history(bool upgrade)
    {
        using var home = new TempHome();
        var path = Path.Combine(home.Path, "ledger.db");
        var clock = new FakeTimeProvider();
        var runner = new MigrationRunner(new SqliteConnectionFactory(new SqliteOptions(path)), clock, backupBeforeUpgrade: false);
        var cancellation = TestContext.Current.CancellationToken;
        if (upgrade)
        {
            var previous = await runner.Migrate(LedgerDatabase.Migrations.Take(28).ToArray(), cancellation);
            Assert.True(previous.IsSuccess, previous.IsError ? previous.Error.Message : null);
        }

        var applied = await runner.Migrate(LedgerDatabase.Migrations, cancellation);
        Assert.True(applied.IsSuccess, applied.IsError ? applied.Error.Message : null);
        Assert.Equal("29 reply_reservations,30 card_stage_sessions", LedgerFileTests.Scalar(path,
            "SELECT group_concat(version || ' ' || name, ',' ORDER BY version) FROM schema_version WHERE version IN (29,30)"));
        Assert.Equal("9", LedgerFileTests.Scalar(path, """
            SELECT count(*) FROM sqlite_schema
            WHERE (type = 'table' AND name IN ('card_stage_session','card_stage_turn','reply_reservations'))
               OR (type = 'index' AND name IN ('card_stage_lease','card_stage_outstanding','events_reply_card_state','events_reply_card_version'))
               OR (type = 'trigger' AND name IN ('card_stage_limit','card_stage_launch_event'))
            """));

        const string history = "SELECT json_group_array(json_array(version,name,checksum,applied_at) ORDER BY version) FROM schema_version";
        var before = LedgerFileTests.Scalar(path, history);
        clock.Advance(TimeSpan.FromMinutes(1));
        var replay = await runner.Migrate(LedgerDatabase.Migrations, cancellation);
        Assert.True(replay.IsSuccess, replay.IsError ? replay.Error.Message : null);
        Assert.Equal(before, LedgerFileTests.Scalar(path, history));
    }
}
