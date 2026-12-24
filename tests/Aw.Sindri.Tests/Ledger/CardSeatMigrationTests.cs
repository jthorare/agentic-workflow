using Aw.Kernel.Data;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>Migration 'card_seat' (issue 6030): one card has one seat, also on a file that already holds two agents for one card, and one event key wakes it once.</summary>
[Lane(TestLane.Integration)]
public sealed class CardSeatMigrationTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_agents_of_one_card_stop_at_paused_and_every_other_row_stays()
    {
        var file = await Upgraded(
            "INSERT INTO card_stage_session(card_id,stage_id,state,launch_id) VALUES " +
            "('two','Build','live','LCH-1'), ('two','Review','starting','LCH-2'), ('two','Plan','ended','LCH-3'), " +
            "('one','Build','stopping','LCH-4'), ('one','Plan','paused','LCH-5')");

        Assert.Equal(
            "one/Build/stopping,one/Plan/paused,two/Build/paused,two/Plan/ended,two/Review/paused",
            Scalar(file, "SELECT group_concat(card_id||'/'||stage_id||'/'||state) FROM (SELECT * FROM card_stage_session ORDER BY card_id,stage_id)"));
        Assert.Equal("2", Scalar(file, "SELECT count(*) FROM card_stage_session WHERE reason IS NOT NULL"));
    }

    [Theory]
    [InlineData("starting")]
    [InlineData("live")]
    [InlineData("stopping")]
    public async Task The_file_itself_refuses_a_second_agent_for_a_card(string second)
    {
        var file = await Upgraded("INSERT INTO card_stage_session(card_id,stage_id,state) VALUES ('c','Build','live')");

        var refused = Assert.Throws<SqliteException>(() => Execute(file, $"INSERT INTO card_stage_session(card_id,stage_id,state) VALUES ('c','Review','{second}')"));

        Assert.Contains("UNIQUE constraint failed: card_stage_session.card_id", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_event_key_is_kept_once_per_card()
    {
        var file = await Upgraded(
            "INSERT INTO card_stage_session(card_id,stage_id,state) VALUES ('c','Build','ended'), ('c','Review','ended'), ('d','Build','ended')");
        const string turn = "INSERT INTO card_stage_turn(card_id,stage_id,message_id,move_seq,payload,event_key) VALUES ";
        Execute(file, turn + "('c','Build','m1',1,'{}','ci_failed:abc'), ('d','Build','m2',1,'{}','ci_failed:abc'), ('c','Build','m3',1,'{}',NULL), ('c','Build','m4',1,'{}',NULL)");

        var refused = Assert.Throws<SqliteException>(() => Execute(file, turn + "('c','Review','m5',1,'{}','ci_failed:abc')"));

        Assert.Contains("UNIQUE constraint failed: card_stage_turn.card_id, card_stage_turn.event_key", refused.Message, StringComparison.Ordinal);
    }

    // A file from before the migration that holds 'rows', then opened by this build.
    private async Task<string> Upgraded(string rows)
    {
        var previous = Path.Combine(_home.Path, "previous.db");
        var runner = new MigrationRunner(new SqliteConnectionFactory(new SqliteOptions(previous)), new FakeTimeProvider(), backupBeforeUpgrade: false);
        var version = LedgerDatabase.Migrations.Single(static m => string.Equals(m.Name, "card_seat", StringComparison.Ordinal)).Version;
        Assert.True((await runner.Migrate(LedgerDatabase.Migrations, Token, targetVersion: version - 1)).IsSuccess);
        Execute(previous, rows);
        var home = Path.Combine(_home.Path, "home");
        _ = Directory.CreateDirectory(home);
        var file = Path.Combine(home, "ledger.db");
        File.Copy(previous, file);
        using var database = new LedgerDatabase(new SindriSettings(home, Path.Combine(home, "profile.yaml")), new FakeTimeProvider(KnownInstants.Epoch));
        Assert.True((await database.Writable(Token)).IsSuccess);
        return file;
    }

    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
    }

    private static string? Scalar(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
