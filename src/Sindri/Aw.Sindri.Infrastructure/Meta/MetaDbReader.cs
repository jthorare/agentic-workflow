using System.Globalization;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Home;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Meta;

/// <summary>
/// <see cref="IMetaTeamReader"/> over aw-meta's own database (Boards D12, R5-08; deps.yaml Sindri to Meta, kind db): '$AW_STATE_DIR/meta/teams/&lt;team&gt;/meta.db' for a named
/// team, '$AW_STATE_DIR/meta/meta.db' for the legacy flat layout. The file is opened with Mode=ReadOnly and no pool: this reader never migrates, never sets a pragma and
/// never writes, so aw-meta stays the only writer of its schema. It sits in front of the aw-meta program and does not replace it:
/// <list type="bullet">
/// <item><see cref="Read"/> goes to the program: lanes-context counts tokens from the lanes' transcripts and usage reads the agents, neither of which is in the db.</item>
/// <item><see cref="ReadBoard"/> and <see cref="ReadPrGate"/> read the db first, and the program when the db is missing, has a schema_version below
/// <see cref="MinimumVersion"/> or above <see cref="KnownVersion"/>, or fails to read; the fallback's Problem says why.</item>
/// <item>A <see cref="ReadBoard"/> that names no team goes to the program: only aw-meta knows which team is selected, and the flat meta.db does not hold its team's name.</item>
/// </list>
/// A team name or pull request number that fails <see cref="MetaQueryRules"/> is refused before any path is built, file opened or program run.
/// </summary>
/// <param name="stateRoot">$AW_STATE_DIR.</param>
/// <param name="program">The aw-meta program reader: <see cref="Read"/>, and the fallback.</param>
internal sealed class MetaDbReader(string stateRoot, IMetaTeamReader program) : IMetaTeamReader
{
    /// <summary>The newest meta.db schema this reader knows: Meta's migration 0007_message_not_owner. A newer db goes to the program, which knows its own schema.</summary>
    internal const int KnownVersion = 7;

    /// <summary>The oldest schema that has every table the reader queries (meta_events came in 0006).</summary>
    internal const int MinimumVersion = 6;

    /// <summary>How many of the newest events a board read returns.</summary>
    internal const int BoardEvents = 100;

    private const string FileName = "meta.db";

    public ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken) => program.Read(cancellationToken);

    public ValueTask<MetaTeamsRead> ReadLiveTeams(CancellationToken cancellationToken) => program.ReadLiveTeams(cancellationToken);

    public async ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken)
    {
        if (MetaQueryRules.TeamProblem(team) is { } refused)
        {
            return MetaBoardRead.Empty(team, MetaReadOutcome.Refused, refused);
        }

        var (read, problem) = team is null ? default : await FromDatabase(team, BoardFrom, cancellationToken).ConfigureAwait(false);
        if (read is not null)
        {
            return read;
        }

        var fallback = await program.ReadBoard(team, cancellationToken).ConfigureAwait(false);
        if (fallback.Outcome == MetaReadOutcome.NotSetUp && File.Exists(PathOf(team)))
        {
            return MetaBoardRead.Empty(team, MetaReadOutcome.Unavailable, problem ?? fallback.Problem ?? "aw-meta could not be read");   // why: a team's db is there and nothing could read it, so its questions are unread
        }

        return fallback.Outcome == MetaReadOutcome.Cli ? fallback with { Problem = problem } : fallback;
    }

    public async ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken)
    {
        if ((MetaQueryRules.TeamProblem(team) ?? MetaQueryRules.PrProblem(pr)) is { } refused)
        {
            return MetaPrGate.Empty(pr, team, MetaReadOutcome.Refused, refused);
        }

        var (read, problem) = await FromDatabase(team, (connection, t, ct) => GateFrom(connection, t, pr, ct), cancellationToken).ConfigureAwait(false);
        if (read is not null)
        {
            return read;
        }

        var fallback = await program.ReadPrGate(team, pr, cancellationToken).ConfigureAwait(false);
        return fallback.Outcome == MetaReadOutcome.Cli ? fallback with { Problem = problem } : fallback;
    }

    /// <summary>The db file a team's state lives in. The team was checked by <see cref="MetaQueryRules"/>, so it is one plain path segment.</summary>
    /// <param name="team">The team, or null for the legacy flat layout.</param>
    /// <returns>The path.</returns>
    internal string PathOf(string? team) =>
        team is null ? Path.Combine(stateRoot, "meta", FileName) : Path.Combine(stateRoot, "meta", "teams", team, FileName);

    // The read, or null with why the program should answer instead.
    private async ValueTask<(T? Read, string? Problem)> FromDatabase<T>(string? team, Func<SqliteConnection, string?, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
        where T : class
    {
        var path = PathOf(team);
        if (!File.Exists(path))
        {
            return (null, $"{path} does not exist");
        }

        try
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 5 }.ToString());
            await using (connection.ConfigureAwait(false))
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                var version = await SchemaVersion(connection, cancellationToken).ConfigureAwait(false);
                if (version is < MinimumVersion or > KnownVersion)
                {
                    return (null, string.Create(CultureInfo.InvariantCulture, $"{path} is at schema {version}; this reader knows {MinimumVersion} to {KnownVersion}"));
                }

                return (await read(connection, team, cancellationToken).ConfigureAwait(false), null);
            }
        }
        catch (Exception e) when (e is SqliteException or InvalidDataException or FormatException or InvalidCastException)   // boundary: another program's file; a busy, damaged or unexpected db goes to the program, never a crash
        {
            return (null, $"{path} could not be read ({e.GetType().Name}: {e.Message})");
        }
    }

    private static async Task<long> SchemaVersion(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var command = Command(connection, "SELECT COALESCE(MAX(version), 0) FROM schema_version");
        await using (command.ConfigureAwait(false))
        {
            return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0L);
        }
    }

    private static async Task<MetaBoardRead> BoardFrom(SqliteConnection connection, string? team, CancellationToken cancellationToken)
    {
        var questions = await Rows(
            Command(connection, "SELECT number, asked_by, text, asked_at, answer, answered_at FROM owner_questions WHERE answer IS NULL ORDER BY number"),
            Question,
            cancellationToken).ConfigureAwait(false);
        var answered = await Rows(
            Command(connection, "SELECT number, asked_by, text, asked_at, answer, answered_at FROM (SELECT * FROM owner_questions WHERE answer IS NOT NULL ORDER BY number DESC LIMIT $max) ORDER BY number ASC", ("$max", MetaBoardRead.MaxAnswered)),
            Question,
            cancellationToken).ConfigureAwait(false);
        var mail = await Rows(
            Command(connection, "SELECT seq, lane, text, at, delivered_at FROM lane_mail WHERE settled_at IS NULL ORDER BY seq"),
            static r => new MetaLaneMail(r.GetInt64(0), r.GetString(1), r.GetString(2), SqliteRead.GetTimestamp(r, 3), Timestamp(r, 4)),
            cancellationToken).ConfigureAwait(false);
        var events = await Rows(
            Command(connection, "SELECT id, at, kind, lane, fields FROM (SELECT id, at, kind, lane, fields FROM meta_events ORDER BY id DESC LIMIT $max) ORDER BY id ASC", ("$max", BoardEvents)),
            static r => new MetaEventRow(r.GetInt64(0), SqliteRead.GetTimestamp(r, 1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetString(4)),
            cancellationToken).ConfigureAwait(false);
        // why: the 100 newest events of every kind can push a still-open 'lane.down' out of the window, so the alerts read the newest events of their own four kinds as well
        var alertEvents = await Rows(
            Command(connection, "SELECT id, at, kind, lane, fields FROM (SELECT id, at, kind, lane, fields FROM meta_events WHERE kind IN ('lane.down', 'lane.up', 'problem.escalated', 'problem.resolved') ORDER BY id DESC LIMIT $max) ORDER BY id ASC", ("$max", MetaBoardRead.MaxAlertEvents)),
            static r => new MetaEventRow(r.GetInt64(0), SqliteRead.GetTimestamp(r, 1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetString(4)),
            cancellationToken).ConfigureAwait(false);
        return new MetaBoardRead(team, MetaReadOutcome.Database, questions, mail, events, Problem: null) { AnsweredQuestions = answered, AlertEvents = alertEvents };
    }

    private static MetaOwnerQuestion Question(SqliteDataReader r) =>
        new(r.GetInt32(0), r.GetString(1), r.GetString(2), SqliteRead.GetTimestamp(r, 3), r.IsDBNull(4) ? null : r.GetString(4), Timestamp(r, 5));

    private static async Task<MetaPrGate> GateFrom(SqliteConnection connection, string? team, int pr, CancellationToken cancellationToken)
    {
        var gate = MetaPrGate.Empty(pr, team, MetaReadOutcome.Database, problem: null);
        var ready = await Rows(
            Command(connection, "SELECT from_name, at, resolution FROM messages WHERE kind = 'Ready' AND pr = $pr ORDER BY at DESC, seq DESC LIMIT 1", ("$pr", pr)),
            static r => (From: r.GetString(0), At: SqliteRead.GetTimestamp(r, 1), Dismissed: !r.IsDBNull(2) && r.GetString(2) == "Dismissed"),
            cancellationToken).ConfigureAwait(false);
        if (ready.Count == 1)
        {
            gate = gate with { ReadyFrom = ready[0].From, ReadyAt = ready[0].At, ReadyDismissed = ready[0].Dismissed };
        }

        var run = await Rows(
            Command(connection, "SELECT verdict, head, at FROM gates WHERE pr = $pr ORDER BY run DESC LIMIT 1", ("$pr", pr)),
            static r => (Verdict: r.GetString(0), Head: r.GetString(1), At: SqliteRead.GetTimestamp(r, 2)),
            cancellationToken).ConfigureAwait(false);
        if (run.Count == 1)
        {
            gate = gate with { Gate = run[0].Verdict, GateHead = run[0].Head, GateAt = run[0].At };
        }

        var merged = await Rows(Command(connection, "SELECT sha FROM merges WHERE pr = $pr ORDER BY at DESC LIMIT 1", ("$pr", pr)), static r => r.GetString(0), cancellationToken).ConfigureAwait(false);
        var handed = await Value(connection, "merge.queued", cancellationToken).ConfigureAwait(false);
        var dropped = await Value(connection, "queue.dropped", cancellationToken).ConfigureAwait(false);
        return gate with
        {
            MergedSha = merged.Count == 1 ? merged[0] : null,
            HandedToGithub = KvEntry(handed, pr) is not null,
            DroppedAt = KvEntry(dropped, pr) is { } ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : null,
        };
    }

    private static async Task<string?> Value(SqliteConnection connection, string key, CancellationToken cancellationToken)
    {
        var values = await Rows(Command(connection, "SELECT value FROM kv WHERE key = $key", ("$key", key)), static r => r.GetString(0), cancellationToken).ConfigureAwait(false);
        return values.Count == 1 ? values[0] : null;
    }

    /// <summary>
    /// The UTC ticks of one pull request's entry in a kv list aw-meta writes as comma-separated "pr=ticks" ('queue.dropped') or "pr=ticks=head" ('merge.queued')
    /// (Aw.Meta.Core QueueDrops and MergeQueued), or null when it has none. A malformed entry is skipped, as aw-meta's own parser skips it.
    /// </summary>
    /// <param name="stored">The kv value, or null.</param>
    /// <param name="pr">The pull request number.</param>
    /// <returns>The ticks, or null.</returns>
    internal static long? KvEntry(string? stored, int pr)
    {
        foreach (var entry in (stored ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('=');
            if (parts.Length is 2 or 3
                && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number == pr
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks <= DateTimeOffset.MaxValue.UtcTicks)
            {
                return ticks;
            }
        }

        return null;
    }

    private static DateTimeOffset? Timestamp(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : SqliteRead.GetTimestamp(reader, ordinal);

    // only string constants of this class reach it; every value is a bound parameter
#pragma warning disable CA2100
    private static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        return command;
    }
#pragma warning restore CA2100

    private static async Task<List<T>> Rows<T>(SqliteCommand command, Func<SqliteDataReader, T> map, CancellationToken cancellationToken)
    {
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var rows = new List<T>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add(map(reader));
                }

                return rows;
            }
        }
    }
}
