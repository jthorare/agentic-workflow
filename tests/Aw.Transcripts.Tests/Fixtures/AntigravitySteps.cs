using System.Text;
using Microsoft.Data.Sqlite;

namespace Aw.Transcripts.Tests.Fixtures;

/// <summary>Synthetic Antigravity conversations: a database of protobuf steps, with only the fields the reader takes.</summary>
internal static class AntigravitySteps
{
    /// <summary>A typed prompt.</summary>
    public static (int Type, byte[] Payload) User(string text, DateTimeOffset? at) => (14, [.. Number(1, 14), .. Bytes(5, Time(at)), .. Bytes(19, Bytes(3, Text(1, text)))]);

    /// <summary>An assistant message.</summary>
    public static (int Type, byte[] Payload) Said(string text, DateTimeOffset? at) => (15, [.. Number(1, 15), .. Bytes(5, Time(at)), .. Bytes(20, Text(1, text))]);

    /// <summary>A tool call.</summary>
    public static (int Type, byte[] Payload) Call(string name, DateTimeOffset? at) => (132, [.. Number(1, 132), .. Bytes(5, [.. Time(at), .. Bytes(4, Text(2, name))])]);

    /// <summary>Writes the conversation, and the summary that names its folder when <paramref name="folder"/> is given.</summary>
    public static void Write(TempRoots roots, string id, string? folder, params (int Type, byte[] Payload)[] steps)
    {
        _ = Directory.CreateDirectory(roots.Antigravity);
        using (var db = Open(roots, id))
        {
            Run(db, "CREATE TABLE steps(idx INTEGER PRIMARY KEY, step_type INTEGER, status INTEGER, step_format INTEGER, step_payload BLOB)");
            for (var i = 0; i < steps.Length; i++)
            {
                Add(db, i, steps[i]);
            }
        }

        if (folder is not null)
        {
            Summarize(roots, id, folder, parent: "");
        }
    }

    /// <summary>Writes the summary that names the conversation's folder and the one that started it.</summary>
    public static void Summarize(TempRoots roots, string id, string folder, string parent)
    {
        using var db = Open(Path.Combine(roots.Antigravity, "..", "conversation_summaries.db"));
        Run(db, "CREATE TABLE conversation_summaries(conversation_id TEXT, workspace_uris TEXT, parent_conversation_id TEXT)");
        Run(db, "INSERT INTO conversation_summaries VALUES($id, $uris, $parent)", ("$id", id), ("$uris", $"[\"file://{folder}\"]"), ("$parent", parent));
    }

    /// <summary>Opens the conversation as the running agent does: what it adds stays in the WAL while the connection is open.</summary>
    public static SqliteConnection Live(TempRoots roots, string id)
    {
        var db = Open(roots, id);
        Run(db, "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;");
        return db;
    }

    /// <summary>Writes one step at its index, in place of one that stands there; the status is 3 (done), 8 (generating) or 11 (queued).</summary>
    public static void Add(SqliteConnection db, long index, (int Type, byte[] Payload) step, int status = 3) =>
        Run(db, "INSERT OR REPLACE INTO steps VALUES($idx, $type, $status, 0, $payload)", ("$idx", index), ("$type", step.Type), ("$status", status), ("$payload", step.Payload));

    private static SqliteConnection Open(TempRoots roots, string id) => Open(Path.Combine(roots.Antigravity, id + ".db"));

    private static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        return db;
    }

    private static void Run(SqliteConnection db, string text, params (string Name, object Value)[] values)
    {
        using var sql = db.CreateCommand();
        sql.CommandText = text;
        foreach (var (name, value) in values)
        {
            _ = sql.Parameters.AddWithValue(name, value);
        }

        _ = sql.ExecuteNonQuery();
    }

    private static byte[] Time(DateTimeOffset? at) => at is { } time ? Bytes(1, Number(1, (ulong)time.ToUnixTimeSeconds())) : [];

    private static byte[] Text(int field, string text) => Bytes(field, Encoding.UTF8.GetBytes(text));

    private static byte[] Bytes(int field, byte[] value) => [.. Varint(((ulong)field << 3) | 2), .. Varint((ulong)value.Length), .. value];

    private static byte[] Number(int field, ulong value) => [.. Varint((ulong)field << 3), .. Varint(value)];

    private static List<byte> Varint(ulong value)
    {
        List<byte> bytes = [];
        for (; value >= 0x80; value >>= 7)
        {
            bytes.Add((byte)(value | 0x80));
        }

        bytes.Add((byte)value);
        return bytes;
    }
}
