using Aw.Kernel.Data;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Ledger;

[Lane(TestLane.Integration)]
public sealed class CardStageSessionTests
{
    private const string Insert = "INSERT INTO card_stage_turn(card_id,stage_id,message_id,move_seq,payload) VALUES ";

    [Fact]
    public async Task Upgrade_preserves_one_owner_and_one_active_turn_per_stage()
    {
        using var home = new TempHome();
        var path = Path.Combine(home.Path, "ledger.db");
        var runner = new MigrationRunner(new SqliteConnectionFactory(new SqliteOptions(path)), new FakeTimeProvider(), backupBeforeUpgrade: false);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.True((await runner.Migrate(LedgerDatabase.Migrations, cancellation, targetVersion: 28)).IsSuccess);
        Assert.True((await runner.Migrate(LedgerDatabase.Migrations, cancellation)).IsSuccess);
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=True");
        connection.Open();
        using var command = connection.CreateCommand();

        void Execute(string sql)
        {
            command.CommandText = sql;
            _ = command.ExecuteNonQuery();
        }

        const string claim = "INSERT INTO card_stage_session(card_id, stage_id) VALUES ('c','s')";
        Execute(claim);
        Refused(claim);
        Execute(Insert + "('c','s','a',7,'hello')");
        Refused(Insert + "('c','s','a',7,'changed')");
        Refused(Insert + "('c','other','a',7,'hello')");
        Execute(Insert + "('c','s','b',7,'world')");
        Execute("UPDATE card_stage_turn SET state='uncertain', generation=1 WHERE message_id='a'");
        const string dispatch = "UPDATE card_stage_turn SET state='dispatched', generation=1 WHERE message_id='b'";
        Refused(dispatch);
        Execute("UPDATE card_stage_turn SET state='confirmed' WHERE message_id='a'");
        Execute(dispatch);
        CheckCapacity(Execute, Refused);

        void Refused(string sql) => Assert.Equal(19, Assert.Throws<SqliteException>(() => Execute(sql)).SqliteErrorCode);
    }

    private static void CheckCapacity(Action<string> execute, Action<string> refused)
    {
        execute("UPDATE card_stage_turn SET state='confirmed' WHERE message_id='b'");
        execute(Insert + "('c','s','big',7,printf('%.*c',524288,'é'))");
        refused(Insert + "('c','s','next',7,'x')");
        execute("UPDATE card_stage_turn SET outcome='cancelled' WHERE message_id='big'");
        execute("WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<32) " +
            "INSERT INTO card_stage_turn(card_id,stage_id,message_id,move_seq,payload) SELECT 'c','s',i,7,'x' FROM n");
        refused(Insert + "('c','s','next',7,'x')");
        execute("UPDATE card_stage_turn SET outcome='cancelled' WHERE message_id='1'");
        execute(Insert + "('c','s','next',7,'x')");
    }
}
