using System.Globalization;
using System.Security.Cryptography;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Infrastructure.Meta;
using Aw.Sindri.Testing;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>
/// The meta.db reader of Boards (D12, R5-08) on a real meta.db built by running Meta's own migration files (src/Meta/Aw.Meta.Infrastructure/Sqlite/Migrations, in order):
/// named-team and legacy paths, owner questions, lane mail, events and one pull request's gate read from the db; a missing db, an unknown schema and a bad team fall
/// back or refuse; the file is never written. <see cref="MetaDbReader.Read"/> itself stays the program's (the contract runs over a fake program).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class MetaDbReaderTests : MetaTeamReaderContract, IDisposable
{
    private static readonly DateTimeOffset _at = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _later = _at.AddMinutes(5);
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aw-metadb-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Delete(recursive: true);

    // why: a new Meta migration may rename or drop what the reader queries; this fails until someone checks the queries and bumps KnownVersion
    [Fact]
    public void Metas_newest_migration_is_the_schema_the_reader_knows() =>
        Assert.Equal(MetaDbReader.KnownVersion, Migrations().Max(static m => m.Version));

    [Fact]
    public async Task A_named_teams_board_reads_from_its_db()
    {
        var program = new FakeMetaTeamReader(Team);
        await using (var db = await Create("teams/boards/meta.db"))
        {
            await Exec(db, "INSERT INTO owner_questions (asked_by, text, asked_at) VALUES ('aw-dec15-boards', 'ship the radar?', $at)", ("$at", Stamp(_at)));
            await Exec(db, "INSERT INTO owner_questions (asked_by, text, asked_at, answer, answered_at) VALUES ('aw-dec15-ui', 'old', $at, 'yes', $at)", ("$at", Stamp(_at)));
            await Exec(db, "INSERT INTO lane_mail (lane, text, at, delivered_at) VALUES ('codex', 'rebase on main', $at, $at)", ("$at", Stamp(_at)));
            await Exec(db, "INSERT INTO lane_mail (lane, text, at, settled_at) VALUES ('codex', 'done', $at, $at)", ("$at", Stamp(_at)));
            await Exec(db, "INSERT INTO meta_events (at, kind, lane, fields) VALUES ($at, 'gate.started', 'ui', '{\"pr\":4916}')", ("$at", Stamp(_at)));
        }

        var board = await Reader(program).ReadBoard("boards", Token);

        Assert.Equal(MetaReadOutcome.Database, board.Outcome);
        Assert.Null(board.Problem);
        Assert.Equal("boards", board.Team);
        var question = Assert.Single(board.OwnerQuestions);
        Assert.Equal(new MetaOwnerQuestion(1, "aw-dec15-boards", "ship the radar?", _at, Answer: null, AnsweredAt: null), question);
        Assert.Equal(new MetaOwnerQuestion(2, "aw-dec15-ui", "old", _at, "yes", _at), Assert.Single(board.AnsweredQuestions));
        Assert.Equal(new MetaLaneMail(1, "codex", "rebase on main", _at, _at), Assert.Single(board.LaneMail));
        Assert.Equal(new MetaEventRow(1, _at, "gate.started", "ui", """{"pr":4916}"""), Assert.Single(board.Events));
        Assert.Equal(0, program.BoardReads);
    }

    [Fact]
    public async Task A_pull_requests_gate_reads_ready_gate_merge_queue_and_drop()
    {
        await using (var db = await Create("meta.db"))
        {
            await Exec(db, "INSERT INTO messages (id, from_socket, from_name, body, at, kind, pr) VALUES ('m1', 's', 'aw-dec15-old', 'ready #4916 a', $at, 'Ready', 4916)", ("$at", Stamp(_at)));
            await Exec(db, "INSERT INTO messages (id, from_socket, from_name, body, at, kind, pr, resolution) VALUES ('m2', 's', 'aw-dec15-boards', 'ready #4916 b', $at, 'Ready', 4916, 'Dismissed')", ("$at", Stamp(_later)));
            await Exec(db, "INSERT INTO gates (pr, run, head, main, scopes, verdict, at) VALUES (4916, 1, 'h1', 'm', '', 'Fail', $at)", ("$at", Stamp(_at)));
            await Exec(db, "INSERT INTO gates (pr, run, head, main, scopes, verdict, at) VALUES (4916, 2, 'h2', 'm', '', 'Pass', $at)", ("$at", Stamp(_later)));
            await Exec(db, "INSERT INTO kv (key, value) VALUES ('merge.queued', $v)", ("$v", string.Create(CultureInfo.InvariantCulture, $"12={_at.UtcTicks}=x,4916={_at.UtcTicks}=h2")));
            await Exec(db, "INSERT INTO kv (key, value) VALUES ('queue.dropped', $v)", ("$v", string.Create(CultureInfo.InvariantCulture, $"4916={_later.UtcTicks}")));
        }

        var gate = await Reader(new FakeMetaTeamReader(Team)).ReadPrGate(team: null, 4916, Token);

        Assert.Equal(MetaReadOutcome.Database, gate.Outcome);
        Assert.Equal(("aw-dec15-boards", _later, true), (gate.ReadyFrom, gate.ReadyAt, gate.ReadyDismissed));
        Assert.Equal(("Pass", "h2", _later), (gate.Gate, gate.GateHead, gate.GateAt));
        Assert.Null(gate.MergedSha);
        Assert.True(gate.HandedToGithub);
        Assert.Equal(_later, gate.DroppedAt);
    }

    [Fact]
    public async Task A_pull_request_with_nothing_recorded_has_no_gate()
    {
        await (await Create("meta.db")).DisposeAsync();

        var gate = await Reader(new FakeMetaTeamReader(Team)).ReadPrGate(team: null, 7, Token);

        Assert.Equal(MetaPrGate.Empty(7, team: null, MetaReadOutcome.Database, problem: null), gate);
    }

    [Fact]
    public async Task A_missing_db_falls_back_to_the_program_and_says_why()
    {
        var program = new FakeMetaTeamReader(Team) { Board = new MetaBoardRead(Team: null, MetaReadOutcome.Cli, [new MetaOwnerQuestion(3, "x", "q", _at, Answer: null, AnsweredAt: null)], [], [], Problem: null) };

        var board = await Reader(program).ReadBoard("boards", Token);

        Assert.Equal(MetaReadOutcome.Cli, board.Outcome);
        _ = Assert.Single(board.OwnerQuestions);
        Assert.Contains("does not exist", board.Problem, StringComparison.Ordinal);
        Assert.Equal(1, program.BoardReads);
        Assert.False(File.Exists(Path.Combine(_root.FullName, "meta", "teams", "boards", "meta.db")));
    }

    // why: the flat meta.db holds no team name, and aw-meta may have picked another team than the one that db belongs to
    [Fact]
    public async Task A_board_read_that_names_no_team_is_the_programs_though_a_legacy_db_is_there()
    {
        var theirs = new MetaOwnerQuestion(3, "x", "q", _at, Answer: null, AnsweredAt: null);
        var program = new FakeMetaTeamReader(Team) { Board = new MetaBoardRead("aw-dec17", MetaReadOutcome.Cli, [theirs], [], [], Problem: null) };
        await using (var db = await Create("meta.db"))
        {
            await Exec(db, "INSERT INTO owner_questions (asked_by, text, asked_at) VALUES ('a', 'legacy', $at)", ("$at", Stamp(_at)));
        }

        var board = await Reader(program).ReadBoard(team: null, Token);

        Assert.Equal((MetaReadOutcome.Cli, "aw-dec17", null), (board.Outcome, board.Team, board.Problem));
        Assert.Equal(theirs, Assert.Single(board.OwnerQuestions));
    }

    [Fact]
    public async Task A_db_newer_than_the_reader_knows_falls_back_to_the_program()
    {
        await using (var db = await Create("teams/boards/meta.db"))
        {
            await Exec(db, "INSERT INTO schema_version (version, name, checksum, applied_at) VALUES ($v, 'future', 'x', $at)", ("$v", MetaDbReader.KnownVersion + 1), ("$at", Stamp(_at)));
        }

        var program = new FakeMetaTeamReader(Team) { Board = MetaBoardRead.Empty(team: null, MetaReadOutcome.Cli, "unused") with { Problem = null } };

        var board = await Reader(program).ReadBoard("boards", Token);

        Assert.Equal(MetaReadOutcome.Cli, board.Outcome);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"schema {MetaDbReader.KnownVersion + 1}"), board.Problem, StringComparison.Ordinal);
        Assert.Equal(1, program.BoardReads);
    }

    [Fact]
    public async Task Without_the_program_a_missing_db_is_not_set_up_and_one_that_cannot_be_read_is_a_failure()
    {
        var program = new FakeMetaTeamReader(Team) { Board = MetaBoardRead.Empty(team: null, MetaReadOutcome.NotSetUp, "no aw-meta") };

        var none = await Reader(program).ReadBoard(team: null, Token);
        await (await Create("meta.db")).DisposeAsync();
        await using (var db = await Create("teams/boards/meta.db"))
        {
            await Exec(db, "INSERT INTO schema_version (version, name, checksum, applied_at) VALUES ($v, 'future', 'x', $at)", ("$v", MetaDbReader.KnownVersion + 1), ("$at", Stamp(_at)));
        }

        var legacy = await Reader(program).ReadBoard(team: null, Token);
        var unread = await Reader(program).ReadBoard("boards", Token);

        Assert.Equal((MetaReadOutcome.NotSetUp, "no aw-meta"), (none.Outcome, none.Problem));
        Assert.Equal((MetaReadOutcome.Unavailable, "no aw-meta"), (legacy.Outcome, legacy.Problem));
        Assert.Equal(MetaReadOutcome.Unavailable, unread.Outcome);   // a team's db is there: its questions are unread
        Assert.Contains("is at schema", unread.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_team_is_refused_before_any_file_or_program()
    {
        var program = new FakeMetaTeamReader(Team);

        var board = await Reader(program).ReadBoard("../../etc", Token);
        var gate = await Reader(program).ReadPrGate("boards", 0, Token);

        Assert.Equal((MetaReadOutcome.Refused, MetaReadOutcome.Refused), (board.Outcome, gate.Outcome));
        Assert.Equal(0, program.BoardReads);
    }

    [Fact]
    public async Task Reading_never_changes_the_db_file()
    {
        await using (var db = await Create("teams/boards/meta.db"))
        {
            await Exec(db, "INSERT INTO owner_questions (asked_by, text, asked_at) VALUES ('a', 'q', $at)", ("$at", Stamp(_at)));
        }

        var path = Path.Combine(_root.FullName, "meta", "teams", "boards", "meta.db");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var before = (File.GetLastWriteTimeUtc(path), SHA256.HashData(await File.ReadAllBytesAsync(path, Token)));

        var reader = Reader(new FakeMetaTeamReader(Team));
        _ = await reader.ReadBoard("boards", Token);
        _ = await reader.ReadPrGate("boards", 4916, Token);

        var after = (File.GetLastWriteTimeUtc(path), SHA256.HashData(await File.ReadAllBytesAsync(path, Token)));
        Assert.Equal(before.Item1, after.Item1);
        Assert.Equal(before.Item2, after.Item2);
    }

    [Theory]
    [InlineData("4916=10", 4916, 10L)]
    [InlineData("1=5=h,4916=11=h2", 4916, 11L)]
    [InlineData("4916=x,junk,49160=3", 4916, null)]
    [InlineData("", 4916, null)]
    public void A_kv_list_entry_reads_like_aw_metas_own_parser(string stored, int pr, long? expected) =>
        Assert.Equal(expected, MetaDbReader.KvEntry(stored, pr));

    [Fact]
    public async Task The_newest_answers_are_those_answered_last_not_those_with_the_highest_number()
    {
        const string Insert = "INSERT INTO owner_questions (asked_by, text, asked_at, answer, answered_at) VALUES ('lane', 'q', $at, 'yes', $answered)";
        await using (var db = await Create("teams/boards/meta.db"))
        {
            await Exec(db, Insert, ("$at", Stamp(_at)), ("$answered", Stamp(_at.AddDays(1))));
            for (var n = 0; n < MetaBoardRead.MaxAnswered; n++)
            {
                await Exec(db, Insert, ("$at", Stamp(_at)), ("$answered", Stamp(_at.AddMinutes(n))));
            }
        }

        var board = await Reader(new FakeMetaTeamReader(Team)).ReadBoard("boards", Token);

        Assert.Equal((MetaBoardRead.MaxAnswered, 1), (board.AnsweredQuestions.Count, board.AnsweredQuestions[0].Number));
    }

    protected override IMetaTeamReader Create(MetaTeamRead team) => Reader(new FakeMetaTeamReader(team));

    private MetaDbReader Reader(IMetaTeamReader program) => new(_root.FullName, program);

    // A meta.db as aw-meta leaves it: WAL, every migration file applied in order with its schema_version row. The writer closes before the test reads.
    private async Task<SqliteConnection> Create(string relative)
    {
        var path = Path.Combine(_root.FullName, "meta", relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
        await db.OpenAsync(Token);
        await Exec(db, "PRAGMA journal_mode = WAL");
        await Exec(db, "CREATE TABLE schema_version (version INTEGER PRIMARY KEY, name TEXT NOT NULL, checksum TEXT NOT NULL, applied_at TEXT NOT NULL)");
        foreach (var (version, name, sql) in Migrations())
        {
            await Exec(db, sql);
            await Exec(db, "INSERT INTO schema_version (version, name, checksum, applied_at) VALUES ($v, $n, 'test', $at)", ("$v", version), ("$n", name), ("$at", Stamp(_at)));
        }

        return db;
    }

    private static List<(int Version, string Name, string Sql)> Migrations()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Meta", "Aw.Meta.Infrastructure", "Sqlite", "Migrations");
        return [.. Directory.EnumerateFiles(folder, "*.sql")
            .Select(static f => Path.GetFileNameWithoutExtension(f))
            .Order(StringComparer.Ordinal)
            .Select(name => (int.Parse(name[..4], CultureInfo.InvariantCulture), name, File.ReadAllText(Path.Combine(folder, name + ".sql"))))];
    }

    private static async Task Exec(SqliteConnection db, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        _ = await command.ExecuteNonQueryAsync(Token);
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AgenticWorkflow.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory);
    }
}
