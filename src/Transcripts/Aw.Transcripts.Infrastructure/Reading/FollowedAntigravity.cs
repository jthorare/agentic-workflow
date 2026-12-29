using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Turns;
using Aw.Transcripts.Infrastructure.Files;
using Microsoft.Data.Sqlite;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>
/// One Antigravity conversation that is still being written. A message's position is its step's index plus one. Each page is a query for that page's steps only, so
/// nothing of the conversation is held but the last answer, which is given again while neither the database nor its WAL changed.
/// </summary>
/// <param name="file">The database.</param>
/// <param name="scrub">Takes the secrets out of a text.</param>
internal sealed class FollowedAntigravity(TranscriptFile file, Func<string, string> scrub) : IFollowed
{
    // why: a message never changes for a caller that has it, so what comes after the last finished step waits: it is pending (1), running (2), generating (8) or
    // queued (11). An unfinished step with a finished one after it was left behind by an agent that was stopped.
    private const string Spoken =
        "SELECT idx, CASE WHEN length(step_payload) <= 1048576 AND step_format = 0 THEN step_payload END FROM steps " +
        "WHERE step_type IN (14, 15) AND idx > $after AND idx < $before " +
        "AND idx <= (SELECT MAX(idx) FROM steps WHERE step_type IN (14, 15) AND status NOT IN (1, 2, 8, 11) AND idx >= 0 AND idx < 2147483647)";

    private Stamp? _stamp;
    private (Asked Page, SessionMessages Answer)? _last;

    public ValueTask<bool> Follow(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var database = new FileInfo(file.Path);
            if (!database.Exists)
            {
                return ValueTask.FromResult(false);
            }

            // why: taken before the read, so a write during it is seen the next time
            var summary = AntigravityReader.SummaryPath(file.Path);
            var now = new Stamp(
                new(database.LastWriteTimeUtc, database.Length),
                Stat(file.Path + "-wal"),
                Stat(summary),
                Stat(summary + "-wal"));
            if (now != _stamp)
            {
                (_stamp, _last) = (now, null);
            }

            return ValueTask.FromResult(true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult(false);   // it went away between the two looks
        }
    }

    public ValueTask<SessionMessages?> Page(long? after, int most, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Answer(new Asked(after, Before: null, most), cancellationToken));

    public ValueTask<SessionMessages?> PageBefore(long before, int most, CancellationToken cancellationToken) =>
        ValueTask.FromResult(before < 0 ? null : Answer(new Asked(After: null, before, most), cancellationToken));

    private SessionMessages? Answer(Asked asked, CancellationToken cancellationToken)
    {
        if (_last is { } last && last.Page == asked)
        {
            return last.Answer;
        }

        try
        {
            var about = new ParsedFile();
            AntigravityReader.Summary(file.Path, about);
            if (about.IsSubagent)
            {
                return null;   // its prompts are the parent agent's, no person talks there
            }

            using var db = AntigravityReader.Open(file.Path);
            var answer = asked.Before is { } before && before > End(db) ? null : Read(db, asked, cancellationToken);
            _last = answer is null ? null : (asked, answer);
            return answer;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private SessionMessages Read(SqliteConnection db, Asked asked, CancellationToken cancellationToken)
    {
        if (asked.Most <= 0)
        {
            return new SessionMessages([], Earlier: false, More: false);
        }

        // one more than asked for tells whether others are left out
        var limit = asked.Most == int.MaxValue ? int.MaxValue : asked.Most + 1;
        var said = Said(db, asked, limit, cancellationToken);
        var others = said.Count > asked.Most;
        if (others)
        {
            said.RemoveAt(asked.Most);
        }

        if (asked.After is not null)
        {
            return new SessionMessages(said, Earlier: false, More: others);
        }

        said.Reverse();
        return new SessionMessages(said, Earlier: others, More: false) { Before = others && asked.Before is not null ? said[0].Seq : null };
    }

    private List<SessionMessage> Said(SqliteConnection db, Asked asked, int most, CancellationToken cancellationToken)
    {
        using var command = asked.After is null ? NewestFirst(db) : OldestFirst(db);
        // an index is one less than its position
        _ = command.Parameters.AddWithValue("$after", Math.Max(asked.After ?? 0, 0) - 1);
        _ = command.Parameters.AddWithValue("$before", asked.Before is { } before ? Math.Min(before - 1, int.MaxValue) : int.MaxValue);
        using var rows = command.ExecuteReader();
        List<SessionMessage> said = [];
        while (said.Count < most && rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rows[1] is byte[] payload && rows.GetInt64(0) is >= 0 and < int.MaxValue && Message(rows.GetInt32(0) + 1, payload) is { } message)
            {
                said.Add(message);
            }
        }

        return said;
    }

    private static SqliteCommand NewestFirst(SqliteConnection db)
    {
        var command = db.CreateCommand();
        command.CommandText = Spoken + " ORDER BY idx DESC";
        return command;
    }

    private static SqliteCommand OldestFirst(SqliteConnection db)
    {
        var command = db.CreateCommand();
        command.CommandText = Spoken + " ORDER BY idx";
        return command;
    }

    private SessionMessage? Message(int position, byte[] payload)
    {
        var step = new ParsedFile();
        AntigravityWire.Append(step, position, payload, file.ModifiedAt, scrub);
        return step.Entries is [{ Kind: EntryKind.Human or EntryKind.Assistant, Text.Length: > 0 } entry]
            ? new SessionMessage(position, entry.Kind == EntryKind.Human, entry.At, entry.Text)
            : null;
    }

    // The place right after the last step.
    private static long End(SqliteConnection db)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT COALESCE(MAX(idx), -1) + 2 FROM steps WHERE idx >= 0 AND idx < 2147483647";
        return command.ExecuteScalar() is long end ? end : 0;
    }

    private static FileStamp Stat(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new(info.LastWriteTimeUtc, info.Length) : default;
    }

    private sealed record Asked(long? After, long? Before, int Most);

    private readonly record struct FileStamp(DateTime Written, long Length);

    private sealed record Stamp(FileStamp Database, FileStamp Wal, FileStamp Summary, FileStamp SummaryWal);
}
