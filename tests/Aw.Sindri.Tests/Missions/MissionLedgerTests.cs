using Aw.Kernel.Data;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Integration)]
public sealed class MissionLedgerTests
{
    private const string Mission = "INSERT INTO missions(mission_id,repo,goal,cap,state,current_revision) VALUES ('m','owner/repo','goal',2,'planning',1)";
    private const string Card = "INSERT INTO mission_cards(mission_id,revision,stage_id,attempt,state) VALUES ('m',1,'S1',1,'waiting')";

    [Fact]
    public async Task Migration_applies_on_an_existing_ledger()
    {
        using var ledger = await Open(from: 31);

        Assert.Equal(0L, ledger.Scalar("SELECT count(*) FROM missions"));
    }

    [Fact]
    public async Task Card_keeps_merge_set_by_and_defaults_to_me()
    {
        using var ledger = await Open();
        ledger.Run(Card);
        Assert.Equal("me", ledger.Scalar("SELECT merge FROM mission_cards"));

        ledger.Run("UPDATE mission_cards SET merge='auto', merge_set_by='session-1'");

        Assert.Equal("session-1", ledger.Scalar("SELECT merge_set_by FROM mission_cards"));
    }

    [Fact]
    public async Task Duplicate_stage_attempt_row_is_rejected()
    {
        using var ledger = await Open();
        ledger.Run(Card);

        Assert.Equal(19, Assert.Throws<SqliteException>(() => ledger.Run(Card)).SqliteErrorCode);
    }

    [Fact]
    public async Task Card_session_list_keeps_earlier_attempts()
    {
        using var ledger = await Open();
        const string insert = "INSERT INTO mission_card_sessions(mission_id,stage_id,launch_id,parent_launch_id) VALUES ('m','S1',";

        ledger.Run(insert + "'l1',NULL)");
        ledger.Run(insert + "'l2','l1')");

        Assert.Equal(2L, ledger.Scalar("SELECT count(*) FROM mission_card_sessions WHERE stage_id='S1'"));
    }

    [Fact]
    public async Task Two_revisions_are_kept_and_one_keeps_its_fix_stage()
    {
        using var ledger = await Open();
        const string insert = "INSERT INTO mission_revisions(mission_id,revision,tasks_json,hash,fix_stage) VALUES ('m',";

        ledger.Run(insert + "1,'{}','a',NULL)");
        ledger.Run(insert + "2,'{}','b','S4')");

        Assert.Equal(2L, ledger.Scalar("SELECT count(*) FROM mission_revisions"));
        Assert.Equal("S4", ledger.Scalar("SELECT fix_stage FROM mission_revisions WHERE revision=2"));
    }

    private static async Task<Ledger> Open(int? from = null)
    {
        var home = new TempHome();
        var path = Path.Combine(home.Path, "ledger.db");
        var runner = new MigrationRunner(new SqliteConnectionFactory(new SqliteOptions(path)), new FakeTimeProvider(), backupBeforeUpgrade: false);
        var cancellation = TestContext.Current.CancellationToken;
        if (from is { } version)
        {
            Assert.True((await runner.Migrate(LedgerDatabase.Migrations, cancellation, targetVersion: version)).IsSuccess);
        }

        Assert.True((await runner.Migrate(LedgerDatabase.Migrations, cancellation)).IsSuccess);
        var connection = new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=True");
        connection.Open();
        var ledger = new Ledger(home, connection);
        if (from is null)
        {
            ledger.Run(Mission);
        }

        return ledger;
    }

    private sealed class Ledger(TempHome home, SqliteConnection connection) : IDisposable
    {
        public void Run(string sql) => _ = Command(sql).ExecuteNonQuery();

        public object? Scalar(string sql) => Command(sql).ExecuteScalar();

        public void Dispose()
        {
            connection.Dispose();
            home.Dispose();
        }

        private SqliteCommand Command(string sql)
        {
            var command = connection.CreateCommand();
            command.CommandText = sql;
            return command;
        }
    }
}
