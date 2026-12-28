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
        using (var db = Open(Path.Combine(roots.Antigravity, id + ".db")))
        {
            Run(db, "CREATE TABLE steps(idx INTEGER, step_type INTEGER, step_format INTEGER, step_payload BLOB)");
            for (var i = 0; i < steps.Length; i++)
            {
                Run(db, "INSERT INTO steps VALUES($idx, $type, 0, $payload)", ("$idx", i), ("$type", steps[i].Type), ("$payload", steps[i].Payload));
            }
        }

        if (folder is not null)
        {
            using var db = Open(Path.Combine(roots.Antigravity, "..", "conversation_summaries.db"));
            Run(db, "CREATE TABLE conversation_summaries(conversation_id TEXT, workspace_uris TEXT, parent_conversation_id TEXT)");
            Run(db, "INSERT INTO conversation_summaries VALUES($id, $uris, '')", ("$id", id), ("$uris", $"[\"file://{folder}\"]"));
        }
    }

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
